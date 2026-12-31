using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>An OSM road region on the fixed grid: coarse tiles [I·3, I·3+2] × [J·3, J·3+2] (≈ 6 × 6 km, Gameplay.RoadRegions).</summary>
    public readonly struct RegionKey : IEquatable<RegionKey>, IComparable<RegionKey>
    {
        public readonly int I, J;
        public RegionKey(int i, int j) { I = i; J = j; }
        public static double Size => (double)TileScheduler.CoarseSize * RoadNetwork.RegionTiles;
        public Bounds25833 Bounds => new Bounds25833(I * Size, J * Size, (I + 1) * Size, (J + 1) * Size);
        public static RegionKey Of(double2 p) => new RegionKey((int)math.floor(p.x / Size), (int)math.floor(p.y / Size));
        public bool Contains(double2 p) => Of(p).Equals(this);
        public bool Equals(RegionKey o) => I == o.I && J == o.J;
        public override bool Equals(object obj) => obj is RegionKey k && Equals(k);
        public override int GetHashCode() => (I * 73856093) ^ (J * 19349663);
        public int CompareTo(RegionKey o) => J != o.J ? J.CompareTo(o.J) : I.CompareTo(o.I);
        public override string ToString() => $"Region({I},{J})";

        /// <summary>The regions a box touches (1, 2 or 4 for a padded tile), in a fixed order.</summary>
        public static List<RegionKey> Touching(double minE, double minN, double maxE, double maxN)
        {
            var list = new List<RegionKey>(4);
            int i0 = (int)math.floor(minE / Size), i1 = (int)math.floor(maxE / Size), j0 = (int)math.floor(minN / Size), j1 = (int)math.floor(maxN / Size);
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) list.Add(new RegionKey(i, j));
            return list;
        }
    }

    /// <summary>
    /// One way's stretch inside one region (the whole way when it does not cross a region border): the canonical centre line,
    /// heights, stations and flags that every tile cuts its runs from (<see cref="RoadNetwork"/>).
    /// </summary>
    public sealed class NetPiece
    {
        public long Way; public RoadWay Raw;
        /// <summary>Order along the way (0 for the piece holding the way's start).</summary>
        public int Part;
        public List<double2> Points; public double[] Heights;
        /// <summary>Station: the raw OSM arc length along the whole way (one station system per way, whichever region computes it).</summary>
        public float[] S;
        public bool[] Bridge, Pier, Covered;
        /// <summary><see cref="RoadSample.ShortSight"/> per sample for <see cref="SightKmh"/> (null: not a two-way road at 70 km/h or more).</summary>
        public bool[] Sight; public int SightKmh;
        /// <summary>Cross slope per sample, rise per metre to the left of the direction along the piece (<see cref="Banking"/>; null: flat).</summary>
        public float[] Bank;
        public TunnelKind Tunnel;
        /// <summary>A tube: metres along the tube network to its nearest portal per sample (<see cref="RoadSample.Depth"/>); else null.</summary>
        public float[] Depth;
        /// <summary>Per sample with a pier: the direction of its wall (Bridges.PierAxis); null: across the deck.</summary>
        public double2[] PierAxis;
        /// <summary>Per sample: a pier there would stand on a road, railway or path (at the roads' own widths; the drawn ones are asked in BridgeMesh); null: nowhere.</summary>
        public bool[] NoPier;
        /// <summary>The first / last sample is the OSM way's end (else the point where the way crosses into the next region).</summary>
        public bool StartsWayEnd, EndsWayEnd;
        /// <summary>The way's first / last node is a joint inside a tube or gallery: only ways of the same kind meet there (no portal).</summary>
        public bool JointStart, JointEnd;
        /// <summary>A tube piece's samples from each end drawn as an open road in a cut, before its portal (RoadNetwork.PortalAt).</summary>
        public int OpenStart, OpenEnd;
        /// <summary>Every OSM node of the piece (node key, nearest sample); shared nodes are exactly on their sample. Build only in the
        /// player (null once the network is built; the editor keeps it for the surveys).</summary>
        public List<(long node, int sample)> Nodes;
        /// <summary>The nodes another way of the region shares (or this one again): the junction table's nodes and the link graph's.</summary>
        public List<(long node, int sample)> Shared;
        public double2 Min, Max;
        public byte Class; public double RawLength; public float WayLength;
        public LaneSpec Spec;
        /// <summary>A roundabout ring (tagged, closed and short, or found from its shape).</summary>
        public bool Ring;
    }

    /// <summary>
    /// The road network of one region (plan_20261127_road_network_heights), built once from the region's whole Overpass answer
    /// and a ground function, so nothing depends on which map tiles are loaded or in which order:
    /// <list type="bullet">
    /// <item>every way is cut where it crosses a region border; a region owns the pieces inside it, so each junction node is
    /// solved by exactly one region, with every way through it (they all intersect the region);</item>
    /// <item>plan line per piece (<see cref="RoadGraph.SmoothPlan"/>), resampled per section between its anchors (shared nodes,
    /// border points, ends) so every shared node is a sample; stations from the raw OSM arc length;</item>
    /// <item>decks of tagged bridges and tubes keep the existing deck / tube grading, worked out over the whole raw way and
    /// read at the station; spans found from water keep the per-piece deck grading; both are fixed in the fit;</item>
    /// <item>a border point is pinned to the 1-D fit of the way alone over ±<see cref="PinWindow"/> m of raw line (same in both
    /// regions);</item>
    /// <item>heights: <see cref="NetworkFit"/> over all pieces together — ground, curvature (<see cref="Lambda"/> by class),
    /// one height per shared node, junction plateaus tied (<see cref="TieWeight"/>);</item>
    /// <item>then the covered flags (rank rule), sight flags and node lists.</item>
    /// </list>
    /// </summary>
    public sealed partial class RoadNetwork
    {
        /// <summary>Coarse tiles per road region side: 3 (≈ 6 km), 1 (≈ 2 km) under DETAIL RANGE NEAR. Set once at the start, before any
        /// region is asked for (GameController.PhoneBudget.cs); the road regions (RoadRegions.Tiles) follow it, and their cache keys hold the bounds.</summary>
        public static int RegionTiles = 3;
        /// <summary>Raw arc length either side of a border point over which its pin is fitted (m).</summary>
        public const double PinWindow = 300;
        /// <summary>Grid cell (m) of the index of road segments that may pass under a tagged bridge.</summary>
        const double UnderCell = 50;
        /// <summary>Half width (m) of a rail bed and of a path a bridge pier keeps off (<see cref="Bridges.PierOn"/>).</summary>
        const double RailHalf = 2.5, PathHalf = 1.25;

        /// <summary>A way lying on another over more than this share of its length is a second mapping of it (<see cref="DuplicateWays"/>; owner 2026-12-16, was 0.9).</summary>
        public const double DuplicateShare = 0.5;
        /// <summary>... and over more than this length (m) (owner 2026-12-16).</summary>
        public const double DuplicateMinRun = 10;
        /// <summary>Spacing (m) of the samples along a way in <see cref="DuplicateWays"/>.</summary>
        const double DuplicateStep = 5;
        /// <summary>The band a way counts as lying on is at most this half width (m), whatever its width tag (a 3.5 m lane and a 1 m shoulder;
        /// owner guard 2026-12-17: a <c>width=30</c> service area swallowed the ways beside it).</summary>
        public const double DuplicateMaxBand = 4.5;

        /// <summary>
        /// Roads mapped twice in OSM (owner 2026-12-14, "draw one, log the other"; Ålesund Rv 658 by the tunnel; 50 % rule owner 2026-12-16):
        /// (way, the way it lies on) for every drivable way, not a <c>*_link</c>, whose points every 5 m lie for more than
        /// <see cref="DuplicateShare"/> of its length, and over more than <see cref="DuplicateMinRun"/>, within the band (half width) of a
        /// longer (or, as long, lower-id) way of the same layer (bridge, tunnel) running the same way (±10°). A link merging into its
        /// carriageway is not one, nor a paired carriageway (both one-way, travelling in opposite directions) unless the two overlap by more
        /// than half their width (Rv 658 in Ellingsøytunnelen: one tube mapped as two one-ways 4 m apart).
        /// Guards for real roads (owner 2026-12-17): a way is never dropped in favour of a lower-ranked way (<see cref="DuplicateRank"/>) nor
        /// of a pedestrian, track, path, raceway or ski way (on a tie in rank the car road stays); a one-way that diverges from or merges into
        /// the way it lies on (an end outside the band, or <c>turn:lanes</c> / <c>placement</c> tags) stays; bus, PSV and bus lane ways stay;
        /// the band is capped at <see cref="DuplicateMaxBand"/>; a two-way way is never dropped in favour of a one-way way; ways on different
        /// decks (<see cref="SameDeck"/>: covered, level, layer) are not duplicates.
        /// </summary>
        public static List<(long dup, long of)> DuplicateWays(List<RoadWay> ways)
        {
            var result = new List<(long, long)>();
            for (var steps = DuplicateWaysSteps(ways, () => false, result); steps.MoveNext();) { }
            return result;
        }

        /// <summary><see cref="DuplicateWays"/> in pieces: it yields where <paramref name="pause"/> says so (a town region at once took 100–480 ms).</summary>
        public static IEnumerator DuplicateWaysSteps(List<RoadWay> ways, Func<bool> pause, List<(long, long)> result)
        {
            const double cell = 25;
            var grid = new Dictionary<(int, int), List<(RoadWay w, int i)>>();
            var len = new Dictionary<long, double>(LongKeys.Comparer);
            bool Eligible(RoadWay w) => w?.Nodes != null && w.Nodes.Count >= 2 && ProfileGrader.LaneSpecFor(w.Tags) != null && !(w.Tag("highway")?.EndsWith("_link", System.StringComparison.Ordinal) ?? false);
            foreach (var w in ways)
            {
                if (!Eligible(w)) continue;
                double l = 0;
                for (int i = 0; i + 1 < w.Nodes.Count; i++)
                {
                    l += math.distance(new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N));
                    // Every cell within the band of the segment (a point beside a way can lie in the next cell over).
                    const double m = DuplicateMaxBand;
                    for (int gx = (int)math.floor((math.min(w.Nodes[i].E, w.Nodes[i + 1].E) - m) / cell); gx <= (int)math.floor((math.max(w.Nodes[i].E, w.Nodes[i + 1].E) + m) / cell); gx++)
                        for (int gy = (int)math.floor((math.min(w.Nodes[i].N, w.Nodes[i + 1].N) - m) / cell); gy <= (int)math.floor((math.max(w.Nodes[i].N, w.Nodes[i + 1].N) + m) / cell); gy++)
                        {
                            if (!grid.TryGetValue((gx, gy), out var gl)) grid[(gx, gy)] = gl = new List<(RoadWay, int)>(4);
                            gl.Add((w, i));
                        }
                }
                len[w.Id] = l;
                if (pause()) yield return null;
            }
            foreach (var w in ways)
            {
                if (pause()) yield return null;
                if (!Eligible(w) || len[w.Id] <= DuplicateMinRun || IsBusWay(w)) continue;
                var pts = new List<double2>(w.Nodes.Count); foreach (var p in w.Nodes) pts.Add(new double2(p.E, p.N));
                var samples = ProfileGrader.ResampleEven(pts, DuplicateStep);
                int sw = TravelSign(w);
                if (sw != 0 && LaneTags(w)) continue;   // a lane that splits off or merges in
                int rw = DuplicateRank(w);
                var hits = new Dictionary<long, int>(LongKeys.Comparer); var byId = new Dictionary<long, RoadWay>(LongKeys.Comparer);
                var endHit = new Dictionary<long, int>(LongKeys.Comparer);   // bit 1: the first sample on it, bit 2: the last
                for (int k = 0; k < samples.Count; k++)
                {
                    var p = samples[k];
                    var dir = math.normalizesafe(samples[math.min(k + 1, samples.Count - 1)] - samples[math.max(k - 1, 0)]);
                    if (!grid.TryGetValue(((int)math.floor(p.x / cell), (int)math.floor(p.y / cell)), out var gl)) continue;
                    var seen = new HashSet<long>(LongKeys.Comparer);
                    foreach (var (o, i) in gl)
                    {
                        if (o.Id == w.Id || seen.Contains(o.Id)) continue;
                        int ro = DuplicateRank(o);
                        if (ro < 0 || ro < rw) continue;   // never in favour of a lower-ranked or non-car way
                        if (ro == rw && (len[o.Id] < len[w.Id] || len[o.Id] == len[w.Id] && o.Id > w.Id)) continue;
                        if (sw != 0 && LaneTags(o)) continue;   // ... or lies on a way tagged with its lanes (Rv 213: through|right)
                        if (sw == 0 && TravelSign(o) != 0) continue;   // never a two-way way in favour of a one-way way (owner 2026-12-17)
                        if (!SameDeck(w, o)) continue;   // covered against open, or another level / layer: a different deck (owner 2026-12-17)
                        if (Tunnels.KindOf(o.Tags) != Tunnels.KindOf(w.Tags) || Bridges.IsBridgeTag(o.Tags) != Bridges.IsBridgeTag(w.Tags)) continue;
                        double2 a = new double2(o.Nodes[i].E, o.Nodes[i].N), b = new double2(o.Nodes[i + 1].E, o.Nodes[i + 1].N);
                        var ab = b - a; double l2 = math.lengthsq(ab); if (l2 < 1e-6) continue;
                        double t = math.saturate(math.dot(p - a, ab) / l2);
                        double oh = math.min(ProfileGrader.LaneSpecFor(o.Tags).Value.Half, DuplicateMaxBand);
                        if (math.distance(p, a + t * ab) > oh) continue;   // within the other way's band
                        // The ends on the band (direction aside: an end may turn into the other way at a shared node).
                        if (k == 0) endHit[o.Id] = (endHit.TryGetValue(o.Id, out var e0) ? e0 : 0) | 1;
                        if (k == samples.Count - 1) endHit[o.Id] = (endHit.TryGetValue(o.Id, out var e1) ? e1 : 0) | 2;
                        double along = math.dot(dir, ab / math.sqrt(l2));
                        if (math.abs(along) < math.cos(math.radians(10))) continue;
                        int so = TravelSign(o);
                        // A paired carriageway (one-way in opposite directions) stays unless the two overlap by more than half their width:
                        // Rv 658 in Ellingsøytunnelen, one tube mapped as two one-ways 4 m apart, is drawn once.
                        if (sw != 0 && so != 0 && along * sw * so < 0 && math.distance(p, a + t * ab) > (math.min(ProfileGrader.LaneSpecFor(w.Tags).Value.Half, DuplicateMaxBand) + oh) / 2) continue;
                        seen.Add(o.Id); hits[o.Id] = (hits.TryGetValue(o.Id, out var c) ? c : 0) + 1; byId[o.Id] = o;
                    }
                }
                foreach (var kv in hits)
                    if ((sw == 0 || (endHit.TryGetValue(kv.Key, out var eh) ? eh : 0) == 3)   // a one-way with an end off the band diverges / merges
                        && kv.Value > DuplicateShare * samples.Count && kv.Value * len[w.Id] / samples.Count > DuplicateMinRun) { result.Add((w.Id, kv.Key)); break; }
            }
        }

        /// <summary>
        /// Rank of a way for <see cref="DuplicateWays"/>: motorway 7 … service / living street 1, -1 for ways that are not car roads
        /// (pedestrian, track, path, footway, cycleway, raceway, ski pistes); 0 for other kinds.
        /// </summary>
        internal static int DuplicateRank(RoadWay w)
        {
            if (w.Tag("piste:type") != null) return -1;
            switch (w.Tag("highway"))
            {
                case "motorway": return 7;
                case "trunk": return 6;
                case "primary": return 5;
                case "secondary": return 4;
                case "tertiary": return 3;
                case "unclassified": case "residential": return 2;
                case "service": case "living_street": return 1;
                case "pedestrian": case "track": case "path": case "footway": case "cycleway": case "bridleway": case "steps": case "raceway": return -1;
                default: return 0;
            }
        }

        /// <summary><c>turn:lanes*</c> or <c>placement*</c> tags: a way mapped lane by lane, where lanes split off and merge in.</summary>
        static bool LaneTags(RoadWay w)
        {
            foreach (var k in w.Tags.Keys) if (k.StartsWith("turn:lanes", System.StringComparison.Ordinal) || k.StartsWith("placement", System.StringComparison.Ordinal)) return true;
            return false;
        }

        /// <summary>Same <c>covered</c> (yes or not), <c>level</c> and <c>layer</c> tags: two ways that differ lie on different decks (a parking
        /// garage's covered aisles over the open ones), never a second mapping of each other.</summary>
        static bool SameDeck(RoadWay a, RoadWay b) =>
            (a.Tag("covered") == "yes") == (b.Tag("covered") == "yes") && a.Tag("level") == b.Tag("level") && (a.Tag("layer") ?? "0") == (b.Tag("layer") ?? "0");

        /// <summary>A bus, PSV or bus lane way (kept by <see cref="DuplicateWays"/>: it runs beside the street it lies on).</summary>
        static bool IsBusWay(RoadWay w)
        {
            bool Yes(string k) { var v = w.Tag(k); return v == "yes" || v == "designated"; }
            return w.Tag("highway") == "busway" || w.Tag("service") == "bus" || Yes("bus") || Yes("psv") || w.Tag("busway") != null || w.Tag("lanes:bus") != null || w.Tag("lanes:psv") != null;
        }

        /// <summary>+1 one-way along the node order, -1 against it (<c>oneway=-1</c>), 0 two-way (motorways and roundabouts are one-way unless tagged otherwise).</summary>
        static int TravelSign(RoadWay w)
        {
            var o = w.Tag("oneway");
            if (o == "-1" || o == "reverse") return -1;
            if (o == "yes" || o == "true" || o == "1") return 1;
            if (o == "no") return 0;
            return w.Tag("highway") == "motorway" || w.Tag("junction") == "roundabout" ? 1 : 0;
        }

        /// <summary>
        /// Short tube ways (a lone way under <see cref="Tunnels.UnderpassMax"/>, no other tube at its ends) under a railway or path whose
        /// ground over them stands less than <see cref="Tunnels.UnderpassBank"/> over the lower portal: the DTM shows no embankment, the
        /// structure is a culvert or cattle creep too small for a car's tube, and keeping the tube's crown <see cref="Tunnels.UnderpassRoof"/>
        /// under the track sank its portals and cut the roads meeting them into a trench (Ål, Hallingdal 2026-12-15: a 9 m
        /// <c>tunnel=yes</c> service way under Bergensbanen, the track 0.9 m over the road in the DTM, sank its portals 3.5 m and cut
        /// Eiklesvegen and two service roads into a canyon). Such a way is drawn as an open road (<see cref="Tunnels.Opened"/>), crossing
        /// the track at grade. A track on an embankment keeps the tube, and roads over an underpass keep the sink (Nygård, E18).
        /// </summary>
        internal static HashSet<long> OpenUnderpasses(List<RoadWay> ways, HashSet<long> skip, List<RoadWay> rails, List<RoadWay> paths, Func<Utm33, float> ground)
        {
            var open = new HashSet<long>(LongKeys.Comparer);
            var decks = new List<RoadWay>();
            foreach (var w in ways) if (w?.Nodes != null && w.Nodes.Count > 1 && Tunnels.KindOf(w.Tags) == TunnelKind.None && Bridges.IsBridgeTag(w.Tags) && ProfileGrader.LaneSpecFor(w.Tags) != null) decks.Add(w);
            var tubeUse = new Dictionary<long, int>(LongKeys.Comparer);
            var tubes = new List<RoadWay>();
            foreach (var w in ways)
            {
                if (w?.Nodes == null || w.Nodes.Count < 2 || skip.Contains(w.Id) || Tunnels.KindOf(w.Tags) != TunnelKind.Tube || ProfileGrader.LaneSpecFor(w.Tags) == null) continue;
                tubes.Add(w);
                foreach (var p in w.Nodes) { long k = RoadGraph.NodeKey(p); tubeUse[k] = tubeUse.TryGetValue(k, out var c) ? c + 1 : 1; }
            }
            foreach (var w in tubes)
            {
                long k0 = RoadGraph.NodeKey(w.Nodes[0]), k1 = RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1]);
                if (tubeUse[k0] > 1 || tubeUse[k1] > 1 || RoadGraph.RawLength(w) >= Tunnels.UnderpassMax) continue;
                // Under a tagged bridge (both tags mapping one structure: Lillehammer 2026-12-15, Industrigata tunnel=yes under Rv 213's
                // bridge=yes decks): the deck spans it; drawn open, the deck keeps its headroom over it (UnderPasses).
                if (UnderADeck(w, decks)) { open.Add(w.Id); continue; }
                if (rails == null && paths == null) continue;
                var above = LinesAcross(w, rails, paths);
                if (above.Count == 0) continue;
                var line = new List<double2>(w.Nodes.Count);
                foreach (var p in w.Nodes) line.Add(new double2(p.E, p.N));
                var rawSt = new double[line.Count];
                for (int i = 1; i < line.Count; i++) rawSt[i] = rawSt[i - 1] + math.distance(line[i], line[i - 1]);
                var over = Bridges.UnderPasses(line, rawSt, new HashSet<long>(LongKeys.Comparer) { k0, k1 }, above, ground);
                if (over.Count == 0) continue;
                double top = double.NegativeInfinity;
                foreach (var (_, g, _) in over) top = math.max(top, g);
                double portal = math.min(ground(w.Nodes[0]), ground(w.Nodes[w.Nodes.Count - 1]));
                if (top - portal < Tunnels.UnderpassBank) open.Add(w.Id);
            }
            return open;
        }

        /// <summary>Whether a tube way crosses under one of <paramref name="decks"/> (segments intersect, no node shared).</summary>
        static bool UnderADeck(RoadWay tube, List<RoadWay> decks)
        {
            var mine = new HashSet<long>(LongKeys.Comparer);
            foreach (var p in tube.Nodes) mine.Add(RoadGraph.NodeKey(p));
            foreach (var d in decks)
            {
                bool shares = false;
                foreach (var p in d.Nodes) if (mine.Contains(RoadGraph.NodeKey(p))) { shares = true; break; }
                if (shares) continue;
                for (int i = 0; i + 1 < tube.Nodes.Count; i++)
                    for (int j = 0; j + 1 < d.Nodes.Count; j++)
                    {
                        double2 a0 = new double2(tube.Nodes[i].E, tube.Nodes[i].N), a1 = new double2(tube.Nodes[i + 1].E, tube.Nodes[i + 1].N);
                        double2 b0 = new double2(d.Nodes[j].E, d.Nodes[j].N), b1 = new double2(d.Nodes[j + 1].E, d.Nodes[j + 1].N);
                        if (Bridges.SegmentDistance(a0, a1, b0, b1) == 0) return true;
                    }
            }
            return false;
        }

        /// <summary>Segments of railways and paths (on the ground: no bridge or tunnel tag) whose box meets the tube way's box (Tunnels: an underpass keeps its roof under them).</summary>
        static List<(RoadWay, int)> LinesAcross(RoadWay tube, List<RoadWay> rails, List<RoadWay> paths)
        {
            var list = new List<(RoadWay, int)>();
            double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
            foreach (var p in tube.Nodes) { x0 = math.min(x0, p.E); y0 = math.min(y0, p.N); x1 = math.max(x1, p.E); y1 = math.max(y1, p.N); }
            foreach (var group in new[] { rails, paths })
            {
                if (group == null) continue;
                foreach (var w in group)
                {
                    if (w?.Nodes == null || w.Nodes.Count < 2 || Bridges.IsBridgeTag(w.Tags) || Tunnels.KindOf(w.Tags) != TunnelKind.None) continue;
                    if (w.Tags.TryGetValue("railway", out var rk) && (rk == "razed" || rk == "abandoned" || rk == "disused")) continue;
                    for (int i = 0; i + 1 < w.Nodes.Count; i++)
                        if (math.max(w.Nodes[i].E, w.Nodes[i + 1].E) >= x0 && math.min(w.Nodes[i].E, w.Nodes[i + 1].E) <= x1
                            && math.max(w.Nodes[i].N, w.Nodes[i + 1].N) >= y0 && math.min(w.Nodes[i].N, w.Nodes[i + 1].N) <= y1) list.Add((w, i));
                }
            }
            return list;
        }
        /// <summary>
        /// Two decks of one layer that share a node are one road there, also in the middle of a deck: the lower one comes up to the higher one. Each deck's height was worked out alone and fixed, and a
        /// node inside a deck passed for a crossing: at Kværner (59.90345, 10.78325, 2026-12-31) two slip roads ended 3 m over the road they join. Off: as before.
        /// </summary>
        public static bool DeckNodes = true;
        /// <summary>A raised deck comes down to its own height again at this grade, on over the decks after it.</summary>
        const double DeckRamp = 0.05;
        /// <summary>Surveyed road heights at such nodes (EPSG:25833, NN2000), where known: both decks go there. Empty so far (Kværner: 16.2 by NVDB).</summary>
        public static readonly List<(double2 at, double y)> DeckNodeSurvey = new List<(double2, double)>();
        /// <summary>Nodes where decks were brought together, and those left apart because a deck lies too close over the one that would rise.</summary>
        public int DecksJoined, DecksLeft;

        /// <summary>Brings the fixed heights of decks that share a node together (<see cref="DeckNodes"/>); returns the number of nodes.</summary>
        static int JoinDecks(RoadNetwork net, Dictionary<long, int> nodeCount, List<double[]> fixedH, out int left)
        {
            left = 0; int joined = 0; var pieces = net.Pieces; var at = new Dictionary<(long node, string layer), List<(int pi, int s)>>(); var nodesOf = new Dictionary<int, List<(int s, (long, string) k)>>();
            for (int pi = 0; pi < pieces.Count; pi++)
            {
                var pc = pieces[pi]; if (pc.Tunnel != TunnelKind.None || !Bridges.IsBridgeTag(pc.Raw.Tags)) continue;
                foreach (var (node, s) in pc.Nodes)
                {
                    if (!nodeCount.TryGetValue(node, out var c) || c < 2 || double.IsNaN(fixedH[pi][s])) continue;
                    var k = (node, pc.Raw.Tag("layer") ?? "1"); if (!at.TryGetValue(k, out var l)) at[k] = l = new List<(int, int)>(); l.Add((pi, s));
                    if (!nodesOf.TryGetValue(pi, out var m)) nodesOf[pi] = m = new List<(int, (long, string))>(); m.Add((s, k));
                }
            }
            var todo = new List<((long node, string layer) k, double y, double off)>();
            foreach (var kv in at)
            {
                if (kv.Value.Count < 2) continue; double lo = double.MaxValue, hi = double.MinValue; foreach (var (p, s) in kv.Value) { lo = math.min(lo, fixedH[p][s]); hi = math.max(hi, fixedH[p][s]); }
                if (hi - lo <= 0.02) continue;
                double y = hi; var pos = pieces[kv.Value[0].pi].Points[kv.Value[0].s]; foreach (var t in DeckNodeSurvey) if (math.distance(t.at, pos) < 2) y = t.y;
                todo.Add((kv.Key, y, hi - lo));
            }
            // The largest first; the same order in every region.
            todo.Sort((a, b) => a.off != b.off ? b.off.CompareTo(a.off) : a.k.node.CompareTo(b.k.node));
            foreach (var (k, y, _) in todo)
            {
                // How far each deck sample moves: all of it at the node, less and less along the decks.
                var move = new Dictionary<int, double[]>(); var open = new List<(int pi, int s, double d)>(); foreach (var (p, s) in at[k]) open.Add((p, s, y - fixedH[p][s]));
                for (int guard = 0; open.Count > 0 && guard < 500; guard++)
                {
                    var (p, s, d) = open[open.Count - 1]; open.RemoveAt(open.Count - 1); if (math.abs(d) < 0.005) continue; var pc = pieces[p]; int n = pc.Points.Count;
                    if (!move.TryGetValue(p, out var mv)) move[p] = mv = new double[n];
                    void Along(int step)
                    {
                        double run = 0, from = math.abs(d);
                        for (int i = s; i >= 0 && i < n; i += step)
                        {
                            if (double.IsNaN(fixedH[p][i])) break; if (i != s) run += math.distance(pc.Points[i], pc.Points[i - step]);
                            // As long as it lies over the deck it leaves (a slip road at a small angle) it has that deck's height: its slab stood out of the E18's lane at Drammen (59.62282, 10.19574).
                            double over = i == s || d < 0 ? double.NaN : HeightBeside(pieces, fixedH, at[k], p, pc.Points[i], pc.Spec.Half); if (!double.IsNaN(over)) { from = math.max(0, over - fixedH[p][i]); run = 0; }
                            double m = math.max(0, from - DeckRamp * run); if (m <= 0 && double.IsNaN(over)) break; if (m > math.abs(mv[i])) mv[i] = math.sign(d) * m;
                        }
                    }
                    Along(1); Along(-1);
                    foreach (var (s2, k2) in nodesOf[p]) if (s2 != s && math.abs(mv[s2]) > 0.005) foreach (var (q, t) in at[k2]) if (q != p && !(move.TryGetValue(q, out var o) && math.abs(o[t]) >= math.abs(mv[s2]) - 0.005)) open.Add((q, t, mv[s2]));
                }
                bool blocked = false; foreach (var kv in move) if (blocked = TooClose(pieces, fixedH, kv.Key, kv.Value, move, at[k])) break;
                if (blocked) { left++; continue; }
                foreach (var kv in move) for (int i = 0; i < kv.Value.Length; i++) fixedH[kv.Key][i] += kv.Value[i];
                joined++;
            }
            return joined;
        }

        /// <summary>The height at <paramref name="q"/> of the highest of the decks that meet at the node, where a deck of half width <paramref name="half"/> there still overlaps it; else NaN.</summary>
        static double HeightBeside(List<NetPiece> pieces, List<double[]> fixedH, List<(int pi, int s)> meet, int self, double2 q, float half)
        {
            double hi = double.MinValue; foreach (var (p, s) in meet) hi = math.max(hi, fixedH[p][s]);
            double best = double.PositiveInfinity, h = double.NaN;
            foreach (var (p, s) in meet)
            {
                if (p == self || fixedH[p][s] < hi - 0.02) continue; var o = pieces[p]; double reach = RoadConstants.DeckHalf(o.Spec.Half) + RoadConstants.DeckHalf(half);
                for (int i = 0; i + 1 < o.Points.Count; i++)
                {
                    double2 a = o.Points[i], v = o.Points[i + 1] - a; double l2 = math.lengthsq(v), u = l2 > 1e-9 ? math.dot(q - a, v) / l2 : 0; if (u < 0 || u > 1) continue;
                    double dist = math.distance(q, a + u * v); if (dist < best && dist < reach) { best = dist; h = math.lerp(fixedH[p][i], fixedH[p][i + 1], u); }
                }
            }
            return h;
        }

        /// <summary>A deck lies over the moved one with too little room left under it, and less than before.</summary>
        static bool TooClose(List<NetPiece> pieces, List<double[]> fixedH, int pi, double[] mv, Dictionary<int, double[]> move, List<(int pi, int s)> meet)
        {
            var pc = pieces[pi]; const double need = RoadConstants.OverpassClearance + RoadConstants.DeckThickness;
            for (int oi = 0; oi < pieces.Count; oi++)
            {
                var o = pieces[oi]; if (oi == pi || meet.Exists(x => x.pi == oi) && meet.Exists(x => x.pi == pi) || o.Max.x < pc.Min.x || o.Min.x > pc.Max.x || o.Max.y < pc.Min.y || o.Min.y > pc.Max.y) continue;
                for (int j = 0; j + 1 < o.Points.Count; j++)
                {
                    if (double.IsNaN(fixedH[oi][j]) || double.IsNaN(fixedH[oi][j + 1])) continue; double2 a = o.Points[j], v = o.Points[j + 1] - a;
                    for (int i = 0; i + 1 < pc.Points.Count; i++)
                    {
                        if (math.max(mv[i], mv[i + 1]) < 0.05) continue; double2 b = pc.Points[i], w = pc.Points[i + 1] - b; double den = w.x * v.y - w.y * v.x; if (math.abs(den) < 1e-9) continue;
                        double2 ab = a - b; double t = (ab.x * v.y - ab.y * v.x) / den, u = (ab.x * w.y - ab.y * w.x) / den; if (t < 0 || t > 1 || u < 0 || u > 1) continue;
                        double own = math.lerp(fixedH[pi][i], fixedH[pi][i + 1], t), up = math.lerp(mv[i], mv[i + 1], t), over = math.lerp(fixedH[oi][j], fixedH[oi][j + 1], u); if (move.TryGetValue(oi, out var om)) over += math.lerp(om[j], om[j + 1], u);
                        if (over - own > 1 && over - own - up < need) return true;
                    }
                }
            }
            return false;
        }

        /// <summary>Ground weight per metre of road (the unit the curvature weights are relative to).</summary>
        public const double GroundWeight = 1;
        /// <summary>
        /// A way's loose end (a dead end, its end node on no other way) on another road's flat band is tied to it up to this step (m):
        /// it is a connection mapped without its node (Lillehammer 2026-12-15, a driveway ending 3 m from Ågårdvegen's node sat 1.7 m
        /// off it: a step). Other ties keep <see cref="TieMaxStep"/> (terraces and retaining walls are not pulled onto the road).
        /// </summary>
        public const double TieEndStep = 3;

        /// <summary>The variables of the pieces' loose way ends (<see cref="TieEndStep"/>).</summary>
        static HashSet<int> LooseEnds(RoadNetwork net, List<int[]> vars)
        {
            var set = new HashSet<int>();
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var pc = net.Pieces[pi]; int n = pc.Points.Count;
                if (pc.Raw?.Nodes == null || pc.Raw.Nodes.Count < 2) continue;
                if (pc.StartsWayEnd && net.NodeCount.TryGetValue(RoadGraph.NodeKey(pc.Raw.Nodes[0]), out var c0) && c0 == 1) set.Add(vars[pi][0]);
                if (pc.EndsWayEnd && net.NodeCount.TryGetValue(RoadGraph.NodeKey(pc.Raw.Nodes[pc.Raw.Nodes.Count - 1]), out var c1) && c1 == 1) set.Add(vars[pi][n - 1]);
            }
            return set;
        }

        /// <summary>Weight of a junction plateau tie (a sample on another road's flat band near a node they share).</summary>
        public const double TieWeight = 2e5;
        /// <summary>A tie only where the first fit (without ties) left the two roads within this of each other (m).</summary>
        public const double TieMaxStep = 1.5;
        /// <summary>A tie only within this far (m, along both roads) of a node they share, or of the tied road's own way end.</summary>
        public const double TieAlong = 25;

        /// <summary>The cut-off wavelength of the fit by road class (m): longer is smoother (λ = (L / 2π)⁴, ground weight 1/m).</summary>
        public static double CutoffM(byte cls) { switch (cls) { case 0: return 400; case 1: return 340; case 2: return 300; case 3: return 260; case 5: return 160; default: return 200; } }
        public static double Lambda(byte cls) { double l = CutoffM(cls) / (2 * math.PI); return l * l * l * l; }

        public readonly RegionKey Key;
        public readonly List<NetPiece> Pieces = new List<NetPiece>();
        /// <summary>Build only in the player (null once the network is built; the editor keeps them).</summary>
        public Dictionary<long, int> NodeCount;
        public HashSet<long> PublicJunctions;
        /// <summary>NVDB 69 portals with a surveyed road height (x E, y N, z), null without: for the editor's join survey.</summary>
        public List<double3> NvdbPortals;
        /// <summary>Structure joins (<see cref="StructureJoins"/>): per deck end node the joint height it took, per connector way that height.</summary>
        public Dictionary<long, double> JoinY, ConnectorY;
        /// <summary>Build statistics: total and fit milliseconds of work, the largest step, samples, separators, CG iterations, residual.</summary>
        /// <summary>Steps in which no garbage collection ran: their 95th percentile and largest; steps a collection ran in.</summary>
        public double StepP95Ms, WorstStepNoGcMs; public int GcSteps;
        public double WorkMs, FitMs, WorstStepMs, Residual; public int Samples, Separators, Iterations, Steps, Ties, TieCount;

        RoadNetwork(RegionKey key) { Key = key; }

        /// <summary>Work per phase of the last build (ms): pieces, pins, variables, ties, fit, heights, cover.</summary>
        public double[] PhaseMs = new double[7], PhaseMaxMs = new double[7], PhaseMaxNoGcMs = new double[7];
        /// <summary>The fit's own split (NetworkFit.PartMs): assembly, chain elimination, CG, back-substitution.</summary>
        public double[] FitPartMs, FitStepMax;

        /// <summary>A strip (<c>near</c> of <see cref="BuildSteps"/>): a neighbour region's roads worked out only as far as this (m) past the box asked for, and what meets what looked up this much further.
        /// Counted on four tiles of central Oslo (2026-12-28, 8,622 samples in the 60 m outside them): with 500 m the heights are the whole network's, with 400 m up to 2 cm off, with 250 m 7 cm;
        /// 15 to 18 % of the work. Seven tiles there and three at Fetsund: every sample inside the tiles the same to the bit.</summary>
        public const double StripM = 500, StripTopologyM = 300;
        /// <summary>A strip's decks go on as whole decks: the bridge ways joined to one that is in it, however far, and what passes under them (it lifts them). A deck cut off there ended on the ground.</summary>
        static void AddDecksOn(List<RoadWay> ways, List<RoadWay> some)
        {
            static bool Deck(RoadWay w) => w.Nodes != null && w.Nodes.Count > 1 && Bridges.IsBridgeTag(w.Tags); var ends = new HashSet<long>(LongKeys.Comparer); var have = new HashSet<RoadWay>(some); var added = new List<RoadWay>();
            void Ends(RoadWay w) { ends.Add(RoadGraph.NodeKey(w.Nodes[0])); ends.Add(RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1])); }
            foreach (var w in some) if (Deck(w)) Ends(w);
            if (ends.Count == 0) return;
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var w in ways)
                {
                    if (!Deck(w) || have.Contains(w) || !ends.Contains(RoadGraph.NodeKey(w.Nodes[0])) && !ends.Contains(RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1]))) continue;
                    have.Add(w); some.Add(w); Ends(w); grew = true; added.Add(w);
                }
            }
            foreach (var deck in added) foreach (var w in ways) if (w.Nodes != null && !have.Contains(w) && PassesUnder(w, deck)) { have.Add(w); some.Add(w); }
        }
        /// <summary>Whether a way comes within some 20 m of a bridge's line (by the boxes of their segments).</summary>
        public static bool PassesUnder(RoadWay w, RoadWay deck)
        {
            for (int i = 0; i + 1 < deck.Nodes.Count; i++)
            {
                Utm33 a = deck.Nodes[i], b = deck.Nodes[i + 1]; double e0 = math.min(a.E, b.E) - 20, e1 = math.max(a.E, b.E) + 20, n0 = math.min(a.N, b.N) - 20, n1 = math.max(a.N, b.N) + 20;
                for (int k = 0; k + 1 < w.Nodes.Count; k++) { Utm33 p = w.Nodes[k], q = w.Nodes[k + 1]; if (math.max(p.E, q.E) >= e0 && math.min(p.E, q.E) <= e1 && math.max(p.N, q.N) >= n0 && math.min(p.N, q.N) <= n1) return true; }
            }
            return false;
        }
        static bool Reaches(List<Utm33> raw, Bounds25833 b)
        {
            double lo0 = double.MaxValue, lo1 = lo0, hi0 = double.MinValue, hi1 = hi0;
            foreach (var p in raw) { lo0 = math.min(lo0, p.E); hi0 = math.max(hi0, p.E); lo1 = math.min(lo1, p.N); hi1 = math.max(hi1, p.N); }
            return hi0 >= b.MinE && lo0 <= b.MaxE && hi1 >= b.MinN && lo1 <= b.MaxN;
        }
        static bool Reaches(List<double2> raw, Bounds25833 b)
        {
            foreach (var p in raw) if (p.x >= b.MinE && p.x <= b.MaxE && p.y >= b.MinN && p.y <= b.MaxN) return true;
            for (int i = 0; i + 1 < raw.Count; i++) if (RoadGraph.Crosses(raw[i], raw[i + 1], b.MinE, b.MinN, b.MaxE, b.MaxN)) return true;
            return false;
        }

        static RoadWay Stand(RoadWay w, List<Utm33> nodes) => new RoadWay { Id = w.Id, Tags = w.Tags, Nodes = nodes };

        /// <summary>
        /// Build the region's network in steps of at most <paramref name="stepMs"/> (and within the frame's streaming budget).
        /// <paramref name="data"/>: the region's answer (every way that intersects it, whole); <paramref name="ground"/>: the natural
        /// ground anywhere the region's pieces, their border windows and its tubes reach; <paramref name="wet"/> (optional): the
        /// water for bridges found from the map. <paramref name="tubeContext"/>: the tubes its tubes go on into in other regions, and the roads at their
        /// nodes; <paramref name="shared"/>: what the regions agree on about them. <paramref name="near"/>: only the ways that reach this box (<see cref="StripM"/>). <paramref name="pinsOnly"/>: only this region's word on the shared
        /// portals that lie in it goes into <paramref name="shared"/>, no network.
        /// </summary>
        public static IEnumerator BuildSteps(RegionKey key, RoadGraphData data, Func<Utm33, float> ground, Func<double2, bool> wet, Action<RoadNetwork> done, double stepMs = 4, IReadOnlyList<RoadWay> tubeContext = null,
            SharedTubes shared = null, bool pinsOnly = false, Bounds25833? near = null)
        {
            var net = new RoadNetwork(key);
            var sw = Stopwatch.StartNew();
            double work = 0;
            bool Over() => sw.Elapsed.TotalMilliseconds > stepMs || !WorkBudget.Left;
            int cur = 0; double inStep = 0;
            int gcAt = GC.CollectionCount(0);
            var stepTimes = new List<double>(256);
            void Mark()
            {
                double t = sw.Elapsed.TotalMilliseconds; work += t; net.WorstStepMs = math.max(net.WorstStepMs, t); net.Steps++; net.PhaseMs[cur] += t - inStep; net.PhaseMaxMs[cur] = math.max(net.PhaseMaxMs[cur], t); inStep = 0;
                // A step the garbage collector ran in is counted apart: its pause is the whole heap's, not this step's work.
                int gc = GC.CollectionCount(0);
                if (gc != gcAt) { net.GcSteps++; gcAt = gc; } else { stepTimes.Add(t); net.PhaseMaxNoGcMs[cur] = math.max(net.PhaseMaxNoGcMs[cur], t); }
            }
            void Phase(int k) { double t = sw.Elapsed.TotalMilliseconds; net.PhaseMs[cur] += t - inStep; inStep = t; cur = k; }
            var ways = data?.Ways ?? new List<RoadWay>();
            if (near is Bounds25833 nw)
            {
                double t = StripTopologyM; var wide = new Bounds25833(nw.MinE - t, nw.MinN - t, nw.MaxE + t, nw.MaxN + t); var some = new List<RoadWay>();
                foreach (var w in ways) if (w.Nodes != null && Reaches(w.Nodes, wide)) some.Add(w); AddDecksOn(ways, some);
                ways = some;
            }
            // Topology from the whole answer: complete for every node inside the region.
            var nodeCount = new Dictionary<long, int>(LongKeys.Comparer);
            var wayEnds = new Dictionary<long, List<(RoadWay way, bool start)>>(LongKeys.Comparer);
            var drivable = new List<RoadWay>();
            // NVDB 67 / 69 (the bundle): tube floors and portals where NVDB has the tube (Tunnels.NetworkProfiles, F1 / F2); mines and
            // private service tunnel systems are left out (Tunnels.DroppedTubes, owner 2026-12-14).
            var nvdbTubes = shared != null ? shared.Nvdb : data?.TubeRuns != null && data.TubeRuns.Count > 0 || data?.TubePortalMids != null && data.TubePortalMids.Count > 0
                ? new NvdbTubes(data.TubeRuns, data.TubePortals, data.TubePortalMids) : null;
            net.NvdbPortals = nvdbTubes?.PortalHeights;
            var droppedTubes = Tunnels.DroppedTubes(tubeContext != null ? System.Linq.Enumerable.Concat(ways, tubeContext) : ways, nvdbTubes);
            if (droppedTubes.Count > 0) RallyLog.Info($"roads: region {key} leaves out {droppedTubes.Count} service / track tube ways (mines, private tunnel systems)");
            var twice = new List<(long dup, long of)>();
            for (var steps = DuplicateWaysSteps(ways, Over, twice); steps.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            // What the regions decided together holds for all of them.
            if (shared != null) { droppedTubes.ExceptWith(shared.Judged); droppedTubes.UnionWith(shared.Dropped); }
            foreach (var (dup, of) in twice)
            {
                if (shared != null && shared.Judged.Contains(dup)) continue;
                droppedTubes.Add(dup);
                RallyLog.Info($"roads: way {dup} lies on way {of} (mapped twice in OSM): drawn once");
            }
            var known = droppedTubes; if (shared != null) { known = new HashSet<long>(droppedTubes, LongKeys.Comparer); known.UnionWith(shared.Ways); }
            var openUnder = OpenUnderpasses(ways, known, data?.Rails, data?.Paths, ground);
            if (shared != null) openUnder.UnionWith(shared.Opened);
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            if (openUnder.Count > 0) RallyLog.Info($"roads: region {key} draws {openUnder.Count} underpass ways under a railway or path open (no room for a tube without a trench)");
            foreach (var way in ways)
            {
                if (ProfileGrader.LaneSpecFor(way.Tags) == null || way.Nodes == null || way.Nodes.Count < 2 || droppedTubes.Contains(way.Id)) continue;
                drivable.Add(openUnder.Contains(way.Id) ? Tunnels.Opened(way) : way);
                if ((drivable.Count & 511) == 0 && Over()) { Mark(); yield return null; sw.Restart(); }
                foreach (var p in way.Nodes) { var k = RoadGraph.NodeKey(p); nodeCount[k] = nodeCount.TryGetValue(k, out var c) ? c + 1 : 1; }
                foreach (var (k, start) in new[] { (RoadGraph.NodeKey(way.Nodes[0]), true), (RoadGraph.NodeKey(way.Nodes[way.Nodes.Count - 1]), false) })
                {
                    if (!wayEnds.TryGetValue(k, out var l)) wayEnds[k] = l = new List<(RoadWay, bool)>(2);
                    l.Add((way, start));
                }
            }
            net.NodeCount = nodeCount;
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            net.PublicJunctions = new HashSet<long>(LongKeys.Comparer);
            if (!pinsOnly) for (var pj = RoadGraph.PublicJunctionsSteps(ways, net.PublicJunctions, Over); pj.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            var rings = new Dictionary<long, (double2 c, double r)>(LongKeys.Comparer);
            if (!pinsOnly) for (var rs = RoadGraph.FindRingsSteps(ways, wayEnds, rings, Over); rs.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            var portalNodes = new HashSet<long>(LongKeys.Comparer);
            foreach (var way in drivable)
                if (Tunnels.KindOf(way.Tags) == TunnelKind.Tube) { portalNodes.Add(RoadGraph.NodeKey(way.Nodes[0])); portalNodes.Add(RoadGraph.NodeKey(way.Nodes[way.Nodes.Count - 1])); }
            // Tube floors over the tube network (Tunnels.NetworkProfiles): a tube split into ways is one tube, with portals only where
            // another kind of road meets it; tubeContext holds the tubes it goes on into in other regions (and the roads at their nodes).
            var kindUse = new Dictionary<long, (int tube, int gallery)>(LongKeys.Comparer);
            var tubeWays = new List<RoadWay>();
            void CountKinds(RoadWay w)
            {
                var kd = Tunnels.KindOf(w.Tags);
                if (kd == TunnelKind.Tube) tubeWays.Add(w);
                if (kd == TunnelKind.None) return;
                foreach (var p in w.Nodes) { long k = RoadGraph.NodeKey(p); kindUse.TryGetValue(k, out var c); kindUse[k] = kd == TunnelKind.Tube ? (c.tube + 1, c.gallery) : (c.tube, c.gallery + 1); }
            }
            foreach (var way in drivable) CountKinds(way);
            var ctxOther = new Dictionary<long, int>(LongKeys.Comparer);   // context nodes: occurrences on ways that are no tube
            if (tubeContext != null)
                foreach (var w in tubeContext)
                {
                    if (w?.Nodes == null || w.Nodes.Count < 2 || ProfileGrader.LaneSpecFor(w.Tags) == null || droppedTubes.Contains(w.Id)) continue;
                    if (Tunnels.KindOf(w.Tags) == TunnelKind.Tube && !openUnder.Contains(w.Id)) { tubeWays.Add(w); continue; }
                    foreach (var p in w.Nodes) { long k = RoadGraph.NodeKey(p); ctxOther[k] = ctxOther.TryGetValue(k, out var c) ? c + 1 : 1; }
                }
            // A node is open to the outside when a way that is no tube passes it (region ways: all ways there minus the tube ways).
            bool Open(long k) => ctxOther.ContainsKey(k) || nodeCount.TryGetValue(k, out var all) && all > (kindUse.TryGetValue(k, out var c) ? c.tube : 0);
            // Roads under tagged bridges (Bridges.UnderPasses, the deck keeps its headroom over them) and over tubes (an underpass keeps its
            // roof under them): a grid of the segments of every drivable way that is neither a tube nor a tagged bridge, built when the region
            // has a tagged bridge or a tube.
            Dictionary<(int, int), List<(RoadWay, int)>> underGrid = null;
            // (Always: an untagged road over another one is found from the ground too, DryCore.)
            if (drivable.Count > 0) underGrid = new Dictionary<(int, int), List<(RoadWay, int)>>();
            if (underGrid != null)
                for (int wi = 0; wi < drivable.Count; wi++)
                {
                    var way = drivable[wi];
                    if (Tunnels.KindOf(way.Tags) == TunnelKind.Tube || Bridges.IsBridgeTag(way.Tags)) continue;
                    IntoGrid(underGrid, way);
                    if ((wi & 255) == 255 && Over()) { Mark(); yield return null; sw.Restart(); }
                }
            var rawProfiles = new Dictionary<long, (double[] st, double[] h)>(LongKeys.Comparer);
            // Tagged bridge ways by their end nodes: a deck split into ways is graded as one deck (DeckChain).
            var deckEnds = new Dictionary<long, List<RoadWay>>(LongKeys.Comparer);
            foreach (var w in drivable)
                if (Tunnels.KindOf(w.Tags) != TunnelKind.Tube && Bridges.IsBridgeTag(w.Tags))
                    foreach (var k in new[] { RoadGraph.NodeKey(w.Nodes[0]), RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1]) })
                    {
                        if (!deckEnds.TryGetValue(k, out var l)) deckEnds[k] = l = new List<RoadWay>(2);
                        if (!l.Contains(w)) l.Add(w);
                    }
            // … and the decks theirs go on into past the region's border (NeighbourTubes.DeckSteps), with the roads there: at their own nodes and under them.
            if (tubeContext != null)
            {
                var own = new HashSet<long>(LongKeys.Comparer); foreach (var w in ways) if (w != null) own.Add(w.Id);
                foreach (var w in tubeContext)
                {
                    if (w?.Nodes == null || w.Nodes.Count < 2 || ProfileGrader.LaneSpecFor(w.Tags) == null || Tunnels.KindOf(w.Tags) == TunnelKind.Tube || !own.Add(w.Id)) continue;
                    foreach (var p in w.Nodes) { var k = RoadGraph.NodeKey(p); nodeCount[k] = nodeCount.TryGetValue(k, out var c) ? c + 1 : 1; }
                    if (!Bridges.IsBridgeTag(w.Tags)) { if (underGrid != null) IntoGrid(underGrid, w); continue; }
                    foreach (var k in new[] { RoadGraph.NodeKey(w.Nodes[0]), RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1]) }) { if (!deckEnds.TryGetValue(k, out var l)) deckEnds[k] = l = new List<RoadWay>(2); if (!l.Contains(w)) l.Add(w); }
                }
            }
            var tubeJoints = new HashSet<long>(LongKeys.Comparer);
            // Roads crossing over a tube without a shared node at its ends (an underpass): Tunnels.NetworkProfiles keeps the roof under them.
            Dictionary<long, List<(double s, double ground, double reach)>> overTubes = null;
            foreach (var tw in tubeWays)
            {
                List<(double, double, double)> l;
                if (shared == null || !shared.Ways.Contains(tw.Id)) l = RoadsOver(tw, underGrid, data?.Rails, data?.Paths, ground); else shared.Over.TryGetValue(tw.Id, out l);
                if (l != null && l.Count > 0) (overTubes ??= new Dictionary<long, List<(double, double, double)>>(LongKeys.Comparer))[tw.Id] = l;
                if (Over()) { Mark(); yield return null; sw.Restart(); }
            }
            // Structure joins (owner 2026-12-18, Hardangerbrua): a deck that runs into a tunnel mouth, directly or over a short connector,
            // meets the portal at one height (StructureJoins); the tube's portal, the deck's end and the connector all take it.
            // The tubes as their own rules grade them first: a joint is decided only where that portal and the deck's end are far apart.
            var byTube = StructureJoinsOn && deckEnds.Count > 0 && tubeWays.Count > 0 ? DecksByTubes(ways, tubeContext) : new HashSet<RoadWay>();
            // A tube's mouth within reach of a large bridge comes up or down to it (LargePins): its height is needed first too.
            var reach = BridgeTable.On ? ReachOf(drivable) : new Dictionary<long, List<(double y, double d)>>(LongKeys.Comparer);
            bool byLarge = StructureJoinsOn && reach.Count > 0 && tubeWays.Exists(w => reach.ContainsKey(RoadGraph.NodeKey(w.Nodes[0])) || reach.ContainsKey(RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1])));
            Dictionary<long, (double[] st, double[] h, double[] depth)> tubeProfiles = null;
            if (byTube.Count > 0 || byLarge)
                for (var steps = Tunnels.NetworkProfilesSteps(tubeWays, Open, ground, RoadGraph.MinGradeGround, tubeJoints, overTubes, nvdbTubes, null, Over, r => tubeProfiles = r); steps.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            var portalY = new Dictionary<long, double>(LongKeys.Comparer); var portalP = new Dictionary<long, Utm33>(LongKeys.Comparer);
            foreach (var tw in tubeWays)
            {
                if (tubeProfiles == null || !tubeProfiles.TryGetValue(tw.Id, out var tp) || tp.h.Length == 0) continue;
                long k0 = RoadGraph.NodeKey(tw.Nodes[0]), k1 = RoadGraph.NodeKey(tw.Nodes[tw.Nodes.Count - 1]);
                if (!tubeJoints.Contains(k0)) { portalY[k0] = tp.h[0]; portalP[k0] = tw.Nodes[0]; }
                if (!tubeJoints.Contains(k1)) { portalY[k1] = tp.h[tp.h.Length - 1]; portalP[k1] = tw.Nodes[tw.Nodes.Count - 1]; }
            }
            // The joints themselves are decided once the decks' own profiles are known (after DeckOf below).
            var joinY = new Dictionary<long, double>(LongKeys.Comparer); var connectorY = new Dictionary<long, double>(LongKeys.Comparer);
            net.JoinY = joinY; net.ConnectorY = connectorY;
            double JoinAt(Utm33 p) => joinY.TryGetValue(RoadGraph.NodeKey(p), out var y) ? y : double.NaN;
            // Galleries: an end where only galleries meet is no portal either.
            bool GalleryJoint(long k) => kindUse.TryGetValue(k, out var c) && c.gallery >= 2 && nodeCount.TryGetValue(k, out var all) && all == c.gallery;
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            // Segments of the drivable ways (no tube, no tagged bridge) in the cells a line passes.
            List<(RoadWay, int)> Near(List<double2> line)
            {
                var near = new List<(RoadWay, int)>();
                if (underGrid == null) return near;
                var cells = new HashSet<(int, int)>();
                for (int i = 0; i + 1 < line.Count; i++)
                    for (int gx = (int)math.floor(math.min(line[i].x, line[i + 1].x) / UnderCell); gx <= (int)math.floor(math.max(line[i].x, line[i + 1].x) / UnderCell); gx++)
                        for (int gy = (int)math.floor(math.min(line[i].y, line[i + 1].y) / UnderCell); gy <= (int)math.floor(math.max(line[i].y, line[i + 1].y) / UnderCell); gy++)
                            if (cells.Add((gx, gy)) && underGrid.TryGetValue((gx, gy), out var l)) near.AddRange(l);
                return near;
            }
            // The ground of what passes under a deck, without the bridge the terrain model has there.
            IEnumerable<(RoadWay, double)> Overhead()
            {
                foreach (var w in ways) if (w?.Tags != null && Bridges.IsBridgeTag(w.Tags)) yield return (w, RoadConstants.DeckHalf((ProfileGrader.LaneSpecFor(w.Tags) ?? new LaneSpec(3, 0)).Half));
                if (data?.Rails != null) foreach (var w in data.Rails) yield return (w, RailHalf);
                if (data?.Paths != null) foreach (var w in data.Paths) yield return (w, PathHalf);
            }
            var shadows = new DeckShadows(Overhead(), wayEnds, ground);
            // What a deck keeps its headroom over: the road's own graded line there (as at a region's border), not only its ground. The line is stiffer than the ground and does not follow a dip down: 327 more decks were 0.1-1 m
            // too low over a road in the whole country (scan 2026-12-27). Railways and paths: their ground.
            var lineAt = new Dictionary<(long, int, int), double>();
            double LineUnder(RoadWay w, int seg, double u, double g)
            {
                double low = shadows.At(w, seg, u, g);
                if (!DeckShadows.On || w.Tags == null || !w.Tags.TryGetValue("highway", out var kind) || ProfileGrader.LaneSpecFor(w.Tags) == null || Bridges.IsBridgeTag(w.Tags) || Tunnels.KindOf(w.Tags) == TunnelKind.Tube) return low;
                var k = (w.Id, seg, (int)math.round(u * 1000));
                if (!lineAt.TryGetValue(k, out double y))
                {
                    double s = 0; for (int i = 0; i <= seg; i++) { double l = math.distance(new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N)); s += i < seg ? l : l * u; }
                    lineAt[k] = y = BorderPin(w, s, RoadGraph.ClassOf(kind), ground, null, shadows, false);
                }
                return math.max(low, y);
            }
            List<(double s, double ground, double reach)> UnderPasses(RoadWay deck, List<double2> rawLine)
            {
                if (underGrid == null) return null;
                var rawSt = new double[rawLine.Count];
                for (int i = 1; i < rawLine.Count; i++) rawSt[i] = rawSt[i - 1] + math.distance(rawLine[i], rawLine[i - 1]);
                var near = new List<(RoadWay, int)>();
                for (int i = 0; i + 1 < rawLine.Count; i++)
                    for (int gx = (int)math.floor(math.min(rawLine[i].x, rawLine[i + 1].x) / UnderCell); gx <= (int)math.floor(math.max(rawLine[i].x, rawLine[i + 1].x) / UnderCell); gx++)
                        for (int gy = (int)math.floor(math.min(rawLine[i].y, rawLine[i + 1].y) / UnderCell); gy <= (int)math.floor(math.max(rawLine[i].y, rawLine[i + 1].y) / UnderCell); gy++)
                            if (underGrid.TryGetValue((gx, gy), out var l)) near.AddRange(l);
                // A road meeting the bridge at one of its ends joins it; one sharing a node between its ends passes under it (as in the fit).
                var deckNodes = new HashSet<long> { RoadGraph.NodeKey(deck.Nodes[0]), RoadGraph.NodeKey(deck.Nodes[deck.Nodes.Count - 1]) };
                var ls = ProfileGrader.LaneSpecFor(deck.Tags);
                float self = ls == null || Tunnels.KindOf(deck.Tags) == TunnelKind.Tube ? 0f : RoadConstants.DeckHalf(ls.Value.Half);   // tubes: as before (NVDB floors, Stabekk)
                // A deck keeps its headroom over the railways under it too (not trams: they run in the streets and on the bridges; 2026-12-16,
                // the crossing check found decks 0.8–5 m over the track, e.g. Tromsa bru over Dovrebanen).
                if (self > 0 && data?.Rails != null)
                    foreach (var (rw, seg) in LinesAcross(deck, data.Rails, null))
                        if (!(rw.Tags.TryGetValue("railway", out var rk) && rk == "tram")) near.Add((rw, seg));
                return Bridges.UnderPasses(rawLine, rawSt, deckNodes, near, ground, self, DeckShadows.AsBefore.Contains(deck.Id) ? null : LineUnder);
            }
            // Bridge piers keep off the roads, railways and paths under the span (Bridges.MarkSpans, owner 2026-12-14); rails and paths
            // in UnderCell cells by their segments, built at the first tagged bridge.
            Dictionary<(int, int), List<(RoadWay, double)>> lineGrid = null;
            Func<int, bool> PierBlocked(RoadWay deck, List<double2> pts, float half, double2 lo, double2 hi, out List<(double2, double2, double)> lines)
            {
                var under = new List<(double2, double2, double)>();
                lines = under;
                var deckNodes = new HashSet<long>(LongKeys.Comparer);
                foreach (var p in deck.Nodes) deckNodes.Add(RoadGraph.NodeKey(p));
                bool Meets(double2 a, double2 b) => math.max(a.x, b.x) >= lo.x - 20 && math.min(a.x, b.x) <= hi.x + 20 && math.max(a.y, b.y) >= lo.y - 20 && math.min(a.y, b.y) <= hi.y + 20;
                void Add(RoadWay w, double h)
                {
                    if (w?.Nodes == null || w.Id == deck.Id || Bridges.IsBridgeTag(w.Tags) || Tunnels.KindOf(w.Tags) == TunnelKind.Tube) return;
                    foreach (var p in w.Nodes) if (deckNodes.Contains(RoadGraph.NodeKey(p))) return;   // an approach, not under the span
                    for (int i = 0; i + 1 < w.Nodes.Count; i++)
                    {
                        double2 a = new double2(w.Nodes[i].E, w.Nodes[i].N), b = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N);
                        if (Meets(a, b)) under.Add((a, b, h));
                    }
                }
                var seenWays = new HashSet<long>(LongKeys.Comparer);
                if (lineGrid == null)
                {
                    lineGrid = new Dictionary<(int, int), List<(RoadWay, double)>>();
                    foreach (var (group, h) in new[] { (data?.Rails, RailHalf), (data?.Paths, PathHalf) })
                        if (group != null)
                            foreach (var w in group)
                                if (w?.Nodes != null)
                                    for (int i = 0; i + 1 < w.Nodes.Count; i++)
                                        for (int cx = (int)math.floor(math.min(w.Nodes[i].E, w.Nodes[i + 1].E) / UnderCell); cx <= (int)math.floor(math.max(w.Nodes[i].E, w.Nodes[i + 1].E) / UnderCell); cx++)
                                            for (int cy = (int)math.floor(math.min(w.Nodes[i].N, w.Nodes[i + 1].N) / UnderCell); cy <= (int)math.floor(math.max(w.Nodes[i].N, w.Nodes[i + 1].N) / UnderCell); cy++)
                                            {
                                                if (!lineGrid.TryGetValue((cx, cy), out var l)) lineGrid[(cx, cy)] = l = new List<(RoadWay, double)>(2);
                                                if (l.Count == 0 || l[l.Count - 1].Item1 != w) l.Add((w, h));
                                            }
                }
                for (int gx = (int)math.floor((lo.x - 20) / UnderCell); gx <= (int)math.floor((hi.x + 20) / UnderCell); gx++)
                    for (int gy = (int)math.floor((lo.y - 20) / UnderCell); gy <= (int)math.floor((hi.y + 20) / UnderCell); gy++)
                    {
                        if (underGrid != null && underGrid.TryGetValue((gx, gy), out var ul))
                            foreach (var (w, _) in ul) { var ls = ProfileGrader.LaneSpecFor(w.Tags); if (ls != null && seenWays.Add(w.Id)) Add(w, RoadConstants.FlatHalf(ls.Value.Half)); }
                        if (lineGrid.TryGetValue((gx, gy), out var ll))
                            foreach (var (w, h) in ll) if (seenWays.Add(w.Id)) Add(w, h);
                    }
                if (under.Count == 0) return null;
                double foot = RoadConstants.DeckHalf(half) * 0.55;   // the drawn pier's half width (BridgeMesh)
                return i =>
                {
                    var t = math.normalizesafe(pts[math.min(i + 1, pts.Count - 1)] - pts[math.max(i - 1, 0)]);
                    return Bridges.PierOn(pts[i], t, foot, under);
                };
            }
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            float G(double2 p) => ground(new Utm33(p.x, p.y));
            double Gc(double2 p) => math.max(RoadGraph.MinGradeGround, G(p));
            var rb = key.Bounds;
            // ---- Pieces: plan, samples, stations, flags, fixed profiles.
            var fixedH = new List<double[]>();     // per piece: fixed height per sample (NaN: fitted)
            var layered = new List<bool[]>();      // per piece: inside a deck or a tube (not its ends): crosses other layers, joins nothing
            var target = new List<double[]>();     // per piece: the ground the fit pulls towards
            var along = new List<double[]>();      // per piece: plan arc length per sample
            // The deck profile of a tagged bridge way: the whole chain of bridge ways it is part of graded at once, each way its slice.
            // A split on the bridge (DeckSplit): every deck ending there ends at one height. First the highest of their own ends (each deck
            // graded with no split pins: its headroom lifts included); then, over the decks running from split to split, a lower split is
            // raised to within SplitGrade of a higher one (Nylandsveien, Oslo S: splits 8 m apart at 9.7 and 3.3 m). Heights only rise.
            var splitY = new Dictionary<long, double>(LongKeys.Comparer); bool splitsReady = false;
            double OwnEnd(RoadWay o, long k)
            {
                var line = new List<double2>(o.Nodes.Count);
                foreach (var q in o.Nodes) line.Add(new double2(q.E, q.N));
                var (_, oh) = DeckOf(o, line, false);
                return oh == null || oh.Length == 0 ? double.NaN : RoadGraph.NodeKey(o.Nodes[0]) == k ? oh[0] : oh[oh.Length - 1];
            }
            double SplitY(long k)
            {
                if (!splitsReady)
                {
                    splitsReady = true;
                    var own = new Dictionary<long, double>(LongKeys.Comparer);
                    foreach (var kv in deckEnds)
                    {
                        if (!DeckSplit(kv.Key, deckEnds, nodeCount)) continue;
                        double y = double.NaN;
                        foreach (var o in kv.Value) { double e = OwnEnd(o, kv.Key); if (!double.IsNaN(e) && (double.IsNaN(y) || e > y)) y = e; }
                        if (!double.IsNaN(y)) own[kv.Key] = y;
                    }
                    foreach (var kv in SplitHeights(own, deckEnds, nodeCount, e => { double y = double.NaN; foreach (var o in deckEnds[e]) { double own1 = OwnEnd(o, e); if (!double.IsNaN(own1) && !(own1 <= y)) y = own1; } return y; })) splitY[kv.Key] = kv.Value;
                }
                return splitY.TryGetValue(k, out var sy) ? sy : double.NaN;
            }
            // A deck near a large bridge's end ends within ApproachGrade of it, as the roads there do (BridgeApproaches).
            double NearLarge(Utm33 p, long k)
            {
                double inside = BridgeTable.InsideY(new double2(p.E, p.N), 1.5f); if (!double.IsNaN(inside)) return inside;   // the deck is split a few metres before the bridge's end (Loftesnesbrui, 18 m)
                if (!reach.TryGetValue(k, out var l)) return double.NaN;
                double own = Gc(new double2(p.E, p.N)), y = own; foreach (var (ey, d) in l) y = math.clamp(y, ey - ApproachGrade * d, ey + ApproachGrade * d);
                return math.abs(y - own) > 0.01 ? y : double.NaN;
            }
            // A deck at its surveyed heights (BridgeHeights): every way of it has them, and neither end is held by a tunnel's mouth. The survey's length is the way's.
            // A survey line that runs so low over a road, railway or path below that digging it down DigMost would not make room is that one's own line (74 decks, some under the road they cross): the whole deck is graded as before.
            var fits = new Dictionary<long, bool>(LongKeys.Comparer);
            bool Fits(RoadWay w, (double[] s, double[] h) e)
            {
                if (fits.TryGetValue(w.Id, out bool ok)) return ok;
                var line = new List<double2>(w.Nodes.Count); foreach (var p in w.Nodes) line.Add(new double2(p.E, p.N));
                ok = true; var under = UnderPasses(w, line);
                if (under != null) foreach (var (s, g, _) in under) if (Interp(e.s, e.h, s) - RoadConstants.OverpassClearance - RoadConstants.DeckThickness < g - DigMost) { ok = false; break; }
                return fits[w.Id] = ok;
            }
            (double[] st, double[] h)? Surveyed(RoadWay way)
            {
                if (!BridgeHeights.For(way.Id, out var mine)) return null;
                foreach (var (w, _) in DeckChain(way, deckEnds, nodeCount))
                    if (!BridgeHeights.For(w.Id, out var its) || !Fits(w, its) || !double.IsNaN(JoinAt(w.Nodes[0])) || !double.IsNaN(JoinAt(w.Nodes[w.Nodes.Count - 1])) || !double.IsNaN(BridgeTable.InsideY(new double2(w.Nodes[0].E, w.Nodes[0].N)))) return null;
                return mine;
            }
            // Where a surveyed deck ends on another one, the other comes to it.
            double SurveyedEnd(long k)
            {
                if (BridgeHeights.On && deckEnds.TryGetValue(k, out var l)) foreach (var w in l) if (Surveyed(w) is (double[], double[]) v) return RoadGraph.NodeKey(w.Nodes[0]) == k ? v.Item2[0] : v.Item2[v.Item2.Length - 1];
                return double.NaN;
            }
            (double[] st, double[] h) DeckOf(RoadWay way, List<double2> raw, bool splits = true)
            {
                if (Surveyed(way) is (double[], double[]) known) return known;
                double EndAt(Utm33 p)
                {
                    double y = JoinAt(p); long k = RoadGraph.NodeKey(p);
                    if (!double.IsNaN(y)) return y;
                    y = SurveyedEnd(k); if (!double.IsNaN(y)) return y;
                    if (!splits) { y = BridgeTable.InsideY(new double2(p.E, p.N)); return double.IsNaN(y) ? NearLarge(p, k) : y; }   // a split on a large bridge: its surveyed height
                    return DeckSplit(k, deckEnds, nodeCount) ? SplitY(k) : NearLarge(p, k);
                }
                // A deck's end on the ground, a few metres from its other end that another deck holds up: no steeper than the law from there (DeckEndY).
                (double y0, double y1) Ends(Utm33 p0, Utm33 p1, double len)
                {
                    double y0 = EndAt(p0), y1 = EndAt(p1), law = RoadLaws.MaxSlope(RoadLaws.RankOf(way.Tags));
                    if (double.IsNaN(y0) && !double.IsNaN(y1)) y0 = DeckEndY(y1, Gc(new double2(p0.E, p0.N)), len, law); else if (double.IsNaN(y1) && !double.IsNaN(y0)) y1 = DeckEndY(y0, Gc(new double2(p1.E, p1.N)), len, law);
                    if (SagsRaised)
                    {
                        double g0 = double.IsNaN(y0) ? Gc(new double2(p0.E, p0.N)) : y0, g1 = double.IsNaN(y1) ? Gc(new double2(p1.E, p1.N)) : y1;
                        if (double.IsNaN(y0)) y0 = Sag(p0, p1, g0, g1, len); if (double.IsNaN(y1)) y1 = Sag(p1, p0, g1, g0, len);
                    }
                    return (y0, y1);
                }
                // A deck's end in a gorge's ground: the bridge falls to it and the road beyond climbs out again, a kink the law forbids (Sauda, 59.61305, 6.77246: 20 % down and 13 % up). The end lies as high as the road
                // needs that goes on from it, SagMost at most; NaN: on the ground as before.
                // Not one carriageway of two (E18 at 58.9984, 9.5886: 2.8 m apart), nor before a tunnel, where the ground climbs and the road does not (58.1540, 7.9957).
                double Sag(Utm33 p, Utm33 other, double own, double far, double len)
                {
                    if (len < 10 || RoadWidths.IsOneway(way.Tags) || !wayEnds.TryGetValue(RoadGraph.NodeKey(p), out var l)) return double.NaN;
                    double2 at = new double2(p.E, p.N), dir = math.normalizesafe(at - new double2(other.E, other.N)); RoadWay on = null; bool fromStart = false; double best = 0.7;
                    foreach (var (w, start) in l)
                    {
                        if (w == way || w.Nodes.Count < 2 || Bridges.IsBridgeTag(w.Tags) || Tunnels.KindOf(w.Tags) != TunnelKind.None) continue;
                        var q = w.Nodes[start ? 1 : w.Nodes.Count - 2]; double c = math.dot(dir, math.normalizesafe(new double2(q.E, q.N) - at)); if (c > best) { best = c; on = w; fromStart = start; }
                    }
                    if (on == null || !double.IsNaN(JoinAt(on.Nodes[fromStart ? on.Nodes.Count - 1 : 0]))) return double.NaN;
                    double y = own, s = 0, worst = 0, kink = RoadLaws.MaxBreak(RoadLaws.RankOf(way.Tags)); double2 from = at;
                    for (int i = 1; i < on.Nodes.Count && s < SagLook; i++)
                    {
                        var node = on.Nodes[fromStart ? i : on.Nodes.Count - 1 - i]; double2 to = new double2(node.E, node.N); double piece = math.distance(from, to);
                        for (double t = 5; t <= piece && s + t <= SagLook; t += 5) { double d = s + t; if (d < 10) continue; double g = Gc(from + (to - from) * t / piece); worst = math.max(worst, (g - own) / d + (far - own) / len); y = math.max(y, (far * d + g * len - kink * len * d) / (len + d)); }
                        s += piece; from = to;
                    }
                    return worst > SagKink && y > own + 1 ? math.min(y, own + SagMost) : double.NaN;
                }
                var chain = DeckChain(way, deckEnds, nodeCount);
                if (chain.Count < 2)
                {
                    double long1 = 0; for (int i = 1; i < raw.Count; i++) long1 += math.distance(raw[i], raw[i - 1]);
                    var (e0, e1) = Ends(way.Nodes[0], way.Nodes[way.Nodes.Count - 1], long1); return DeckProfile(raw, ground, wet, UnderPasses(way, raw), e0, e1, DeckShadows.AsBefore.Contains(way.Id));
                }
                var line = new List<double2>(); var nodes = new List<Utm33>(); var offs = new List<(double o, double len)>();
                double total = 0;
                foreach (var (w, rev) in chain)
                {
                    double len = 0;
                    for (int i = 0; i < w.Nodes.Count; i++)
                    {
                        var p = w.Nodes[rev ? w.Nodes.Count - 1 - i : i];
                        if (i > 0) len += math.distance(new double2(p.E, p.N), line[line.Count - 1]);
                        if (i == 0 && line.Count > 0) continue;   // the joint node, already there
                        line.Add(new double2(p.E, p.N)); nodes.Add(p);
                    }
                    offs.Add((total, len)); total += len;
                }
                var whole = new RoadWay { Id = way.Id, Tags = way.Tags, Nodes = nodes };
                var (end0, end1) = Ends(nodes[0], nodes[nodes.Count - 1], total);
                var (cst, ch) = DeckProfile(line, ground, wet, UnderPasses(whole, line), end0, end1, DeckShadows.AsBefore.Contains(way.Id));
                for (int c = 0; c < chain.Count; c++)
                {
                    var (w, rev) = chain[c]; var (o, len) = offs[c];
                    var ss = new List<double> { 0 }; var hh = new List<double> { Interp(cst, ch, rev ? o + len : o) };
                    for (int i = 0; i < cst.Length; i++)
                    {
                        double s = rev ? o + len - cst[i] : cst[i] - o;
                        if (s > 1e-6 && s < len - 1e-6) { ss.Add(s); hh.Add(ch[i]); }
                    }
                    ss.Add(len); hh.Add(Interp(cst, ch, rev ? o : o + len));
                    var sa = ss.ToArray(); var ha = hh.ToArray();
                    if (rev) { Array.Sort(sa, ha); }
                    if (!splits) { if (w == way) return (sa, ha); continue; }   // a split's own ends (SplitY): not kept
                    rawProfiles[w.Id] = (sa, ha);
                }
                return rawProfiles[way.Id];
            }
            // Structure joins, judged on the heights the old rules give: the tube's portal unpinned (above) and the deck's end as graded (an
            // overpass's deck ends stand on its headroom ramps, not on the ground: Brynstunnelen, Oslo 2026-12-18, pinned from the ground
            // its deck ends dropped 2 m and the deck's last metres fell 23–29 %).
            var pins = new Dictionary<long, double>(LongKeys.Comparer);
            if (byTube.Count > 0 && portalY.Count > 0)
            {
                var joinEnds = new List<long>();   // the ends of the decks by a tube's mouth
                foreach (var kv in deckEnds) if (kv.Value.Exists(byTube.Contains)) joinEnds.Add(kv.Key);
                var deckEndY = new Dictionary<long, double>(LongKeys.Comparer);
                foreach (long de in joinEnds)
                {
                    foreach (var dw in deckEnds[de])
                    {
                        if (deckEndY.ContainsKey(de)) break;
                        var rawLine = new List<double2>(dw.Nodes.Count);
                        foreach (var p in dw.Nodes) rawLine.Add(new double2(p.E, p.N));
                        var prof = DeckOf(dw, rawLine);
                        if (prof.h != null && prof.h.Length > 0) deckEndY[de] = RoadGraph.NodeKey(dw.Nodes[0]) == de ? prof.h[0] : prof.h[prof.h.Length - 1];
                    }
                    if (Over()) { Mark(); yield return null; sw.Restart(); }
                }
                var portalAt = new Dictionary<long, Utm33>(LongKeys.Comparer); var endOf = new Dictionary<long, long>(LongKeys.Comparer); var linkOf = new Dictionary<long, long>(LongKeys.Comparer);
                var (jy, cy, portalPin) = StructureJoins(joinEnds, wayEnds, nodeCount, ground, nvdbTubes, k => portalY.TryGetValue(k, out var y) ? y : double.NaN,
                    k => deckEndY.TryGetValue(k, out var y) ? y : double.NaN, portalAt, endOf, linkOf);
                if (pinsOnly)
                {
                    bool Mine(long pk) => shared.EndNodes.Contains(pk) && key.Contains(new double2(portalAt[pk].E, portalAt[pk].N));
                    foreach (var kv in portalPin) if (Mine(kv.Key)) shared.Pins[kv.Key] = kv.Value;
                    foreach (var kv in jy) if (Mine(endOf[kv.Key])) shared.Ends[kv.Key] = kv.Value;
                    foreach (var kv in cy) if (Mine(linkOf[kv.Key])) shared.Links[kv.Key] = kv.Value;
                }
                bool Own(long pk) => shared == null || !shared.EndNodes.Contains(pk);
                foreach (var kv in portalPin) if (Own(kv.Key)) pins[kv.Key] = kv.Value;
                foreach (var kv in jy) if (Own(endOf[kv.Key])) joinY[kv.Key] = kv.Value;
                foreach (var kv in cy) if (Own(linkOf[kv.Key])) connectorY[kv.Key] = kv.Value;
            }
            // A portal further behind a large bridge (Åstfjordbrua: Mjønestunnelen, 95 m) stood on the terrain model's cliff, 21 m over the bridge, and the
            // road was 35 % steep. It comes within ApproachGrade of the bridge's end like the road to it; a registered height is kept unless no road could climb to it.
            if (byLarge)
                foreach (var kv in portalY)
                {
                    if (!reach.TryGetValue(kv.Key, out var from) || pins.ContainsKey(kv.Key) || shared != null && shared.Pins.ContainsKey(kv.Key)) continue;
                    var p = new double2(portalP[kv.Key].E, portalP[kv.Key].N); bool agreed = shared != null && shared.EndNodes.Contains(kv.Key);
                    if (agreed ? !pinsOnly || !key.Contains(p) : pinsOnly) continue;   // a tube of more regions: the region the portal lies in decides, once for all
                    bool surveyed = nvdbTubes != null && Tunnels.NvdbPortalHeights && !double.IsNaN(nvdbTubes.PortalHeight(p));
                    if (surveyed && !from.Exists(x => math.abs(kv.Value - x.y) > 0.15 * math.max(20, x.d))) continue;
                    double y = kv.Value; foreach (var (ey, d) in from) y = math.clamp(y, ey - ApproachGrade * d, ey + ApproachGrade * d);
                    if (math.abs(y - kv.Value) > 0.5) { if (agreed) shared.Pins[kv.Key] = y; else pins[kv.Key] = y; }
                }
            if (pinsOnly) yield break;
            if (shared != null)
            {
                foreach (var kv in shared.Pins) pins[kv.Key] = kv.Value;
                foreach (var kv in shared.Ends) joinY[kv.Key] = kv.Value;
                foreach (var kv in shared.Links) connectorY[kv.Key] = kv.Value;
            }
            if (joinY.Count > 0) { rawProfiles.Clear(); splitY.Clear(); splitsReady = false; }   // the decks again, ending at their joints (DeckOf: JoinAt)
            if (Tunnels.Trace != null)
            {
                foreach (var kv in pins) Tunnels.Trace(FormattableString.Invariant($"pin {kv.Key} {kv.Value:0.00}"));
                if (overTubes != null) foreach (var kv in overTubes) { var l = kv.Value.ConvertAll(c => FormattableString.Invariant($"{c.s:0.0}/{c.ground:0.00}/{c.reach:0.0}")); l.Sort(StringComparer.Ordinal); Tunnels.Trace($"over {kv.Key} {string.Join(" ", l)}"); }
            }
            if (tubeProfiles == null || pins.Count > 0)
            {
                tubeJoints.Clear();
                for (var steps = Tunnels.NetworkProfilesSteps(tubeWays, Open, ground, RoadGraph.MinGradeGround, tubeJoints, overTubes, nvdbTubes, k => pins.TryGetValue(k, out var y) ? y : double.NaN, Over, r => tubeProfiles = r); steps.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            }
            var anchors = new List<(int raw, int plan)>();
            foreach (var way in drivable)
            {
                var spec = ProfileGrader.LaneSpecFor(way.Tags).Value;
                int nn = way.Nodes.Count;
                var raw = new List<double2>(nn);
                foreach (var p in way.Nodes) raw.Add(new double2(p.E, p.N));
                bool any = false;
                foreach (var p in raw) if (key.Contains(p)) { any = true; break; }
                for (int i = 0; !any && i + 1 < nn; i++) any = RoadGraph.Crosses(raw[i], raw[i + 1], rb.MinE, rb.MinN, rb.MaxE, rb.MaxN);
                if (!any || near is Bounds25833 nb && !Reaches(raw, nb)) continue;
                var rawSt = new double[nn];
                for (int i = 1; i < nn; i++) rawSt[i] = rawSt[i - 1] + math.distance(raw[i], raw[i - 1]);
                double rawLen = rawSt[nn - 1];
                var tunnel = Tunnels.KindOf(way.Tags);
                bool tube = tunnel == TunnelKind.Tube, tagged = !tube && Bridges.IsBridgeTag(way.Tags);
                byte cls = way.Tags.TryGetValue("highway", out var hk) ? RoadGraph.ClassOf(hk) : (byte)9;
                int part = 0;
                foreach (var (region, pts, idx, st, startEnd, endEnd) in Cut(raw, rawSt))
                {
                    int me = part++;
                    if (!region.Equals(key) || pts.Count < 2) continue;   // another region's piece
                    var nodes = new List<Utm33>(pts.Count);
                    foreach (var p in pts) nodes.Add(new Utm33(p.x, p.y));
                    var stand = Stand(way, nodes);
                    var plan = RoadGraph.SmoothPlan(stand, pts, wayEnds, nodeCount, anchors);
                    var samples = ResampleSections(plan, anchors, out var anchorSample);
                    if (rings.TryGetValue(way.Id, out var circle)) RoadGraph.OntoCircle(samples, circle.c, circle.r, !startEnd, !endEnd);
                    int n = samples.Count;
                    // Stations from the raw arc length at the anchors, plan arc scaled in between.
                    var S = new float[n]; var arc = new double[n];
                    for (int i = 1; i < n; i++) arc[i] = arc[i - 1] + math.distance(samples[i], samples[i - 1]);
                    for (int a = 0; a + 1 < anchors.Count; a++)
                    {
                        int sa = anchorSample[a], sb = anchorSample[a + 1];
                        double r0 = st[anchors[a].raw], r1 = st[anchors[a + 1].raw], pl = arc[sb] - arc[sa];
                        for (int i = sa; i <= sb; i++) S[i] = (float)(pl > 1e-9 ? r0 + (arc[i] - arc[sa]) * (r1 - r0) / pl : r0);
                    }
                    var piece = new NetPiece
                    {
                        Way = way.Id, Raw = way, Part = me, Points = samples, S = S, Tunnel = tunnel, StartsWayEnd = startEnd, EndsWayEnd = endEnd,
                        Class = cls, RawLength = rawLen, WayLength = (float)rawLen, Spec = spec, Bridge = new bool[n], Pier = new bool[n], Covered = new bool[n],
                        Ring = RoadGraph.IsRoundabout(way) || rings.ContainsKey(way.Id),
                    };
                    if (tunnel != TunnelKind.None)
                    {
                        long k0 = RoadGraph.NodeKey(way.Nodes[0]), k1 = RoadGraph.NodeKey(way.Nodes[nn - 1]);
                        piece.JointStart = startEnd && (tube ? tubeJoints.Contains(k0) : GalleryJoint(k0));
                        piece.JointEnd = endEnd && (tube ? tubeJoints.Contains(k1) : GalleryJoint(k1));
                    }
                    // OSM nodes of the piece: shared ones exactly at their anchor sample, the others at the nearest sample.
                    var rawNodes = new List<Utm33>(); var rawIdx = new List<int>();
                    for (int i = 0; i < pts.Count; i++) if (idx[i] >= 0) { rawNodes.Add(nodes[i]); rawIdx.Add(i); }
                    var ns = rawNodes.Count > 0 ? RoadGraph.NodeSamples(Stand(way, rawNodes), samples) : new List<(long, int)>();
                    var exact = new Dictionary<int, int>();
                    for (int a = 0; a < anchors.Count; a++) exact[anchors[a].raw] = anchorSample[a];
                    for (int k = 0; k < ns.Count; k++) if (exact.TryGetValue(rawIdx[k], out var es)) ns[k] = (ns[k].Item1, es);
                    piece.Nodes = ns;
                    double2 lo = samples[0], hi = samples[0];
                    foreach (var p in samples) { lo = math.min(lo, p); hi = math.max(hi, p); }
                    piece.Min = lo; piece.Max = hi;
                    // Ground and fixed heights.
                    var g = new double[n]; var fx = new double[n]; var lay = new bool[n];
                    for (int i = 0; i < n; i++) { g[i] = tube || tagged ? Gc(samples[i]) : shadows.At(way, S[i], Gc(samples[i])); fx[i] = double.NaN; }
                    if (tube || tagged)
                    {
                        if (!rawProfiles.TryGetValue(way.Id, out var prof)) rawProfiles[way.Id] = prof = tube ? (tubeProfiles[way.Id].st, tubeProfiles[way.Id].h) : DeckOf(way, raw);
                        for (int i = 0; i < n; i++) fx[i] = Interp(prof.st, prof.h, S[i]);
                        if (tube)
                        {
                            var tp = tubeProfiles[way.Id];
                            piece.Depth = new float[n];
                            for (int i = 0; i < n; i++) piece.Depth[i] = (float)Interp(tp.st, tp.depth, S[i]);
                            // The drawn portal where the mountain begins (PortalAt): the stretch outside is an open road in a cut at the floor's height.
                            // A portal node two tube ways share (one tube's halves splitting at the mouth) keeps its portal on the node (SharedMouthOnNode).
                            bool Shared(long k) => SharedMouthOnNode && kindUse.TryGetValue(k, out var ku) && ku.tube > 1;
                            if (startEnd && !piece.JointStart && !Shared(RoadGraph.NodeKey(way.Nodes[0]))) piece.OpenStart = PortalAt(samples, arc, fx, Gc, spec, false, TubeTags.MouthOf(way.Tags, false));
                            if (endEnd && !piece.JointEnd && !Shared(RoadGraph.NodeKey(way.Nodes[nn - 1]))) piece.OpenEnd = PortalAt(samples, arc, fx, Gc, spec, true, TubeTags.MouthOf(way.Tags, true));
                            if (piece.OpenStart + piece.OpenEnd > n - 3) piece.OpenStart = piece.OpenEnd = 0;
                        }
                        if (tagged)
                        {
                            var core = new bool[n]; for (int i = 0; i < n; i++) core[i] = true;
                            var blocked = PierBlocked(way, samples, spec.Half, piece.Min, piece.Max, out var lines);
                            Bridges.MarkSpans(arc, core, piece.Bridge, piece.Pier, blocked);
                            if (BridgePiers.For(way.Id, out var register)) BridgePiers.Place(register, S, piece.Pier, blocked);   // as many as the register's longest span leaves room for
                            if (BridgeTable.Of(samples, out int b0, out int b1) != null) Array.Clear(piece.Pier, b0, b1 - b0 + 1);   // a large bridge: its towers and piers are BridgeShapes'
                            piece.PierAxis = PierAxes(samples, piece.Pier, lines); piece.NoPier = Taken(piece.Pier, blocked);
                            for (int i = 0; i < n; i++) piece.Bridge[i] = true;
                        }
                        for (int i = 0; i < n; i++) lay[i] = !(i == 0 && startEnd || i == n - 1 && endEnd);
                    }
                    else
                    {
                        var blocked = PierBlocked(way, samples, spec.Half, piece.Min, piece.Max, out var lines);
                        var spans = RoadGraph.FindBridges(stand, spec, samples, ground, wet, piece.Bridge, piece.Pier, out _, out var wetAt, al => DryCore(way, samples, al, Near(samples), ground), blocked);
                        if (spans.Count > 0) { piece.PierAxis = PierAxes(samples, piece.Pier, lines); piece.NoPier = Taken(piece.Pier, blocked); }
                        // Way ends: the fitted end ground (a portal's rock face, an abutment's slope); not at a region border.
                        if (spans.Count == 0 || !piece.Bridge[0] && !piece.Bridge[n - 1])
                        {
                            var ends = (double[])g.Clone();
                            RoadGraph.EndGround(ends, arc);
                            if (startEnd && endEnd) { RoadGraph.PortalEnds(stand, ends, arc, portalNodes); g = ends; }   // the whole way: as graded before
                            else { if (startEnd) g[0] = ends[0]; if (endEnd) g[n - 1] = ends[n - 1]; }
                        }
                        if (spans.Count > 0)
                        {
                            // The existing deck grading over the piece, fixed on its spans.
                            var deck = (double[])g.Clone();
                            Bridges.BridgeRaw(deck, arc, spans);
                            var dh = ProfileGrader.SmoothRoadHeights(deck, ProfileGrader.SampleStep, pinEnds: true);
                            Bridges.ApplyProfile(samples, arc, dh, spans, wetAt, p => G(p));
                            // Headroom over the roads passing under its spans (a span over a road found from the ground, DryCore).
                            var under = UnderPasses(stand, samples)?.FindAll(u => spans.Exists(sp => u.s >= arc[sp.I0] && u.s <= arc[sp.I1]));
                            if (under != null && under.Count > 0) Bridges.KeepHeadroom(arc, dh, under);   // only the spans are fixed below
                            foreach (var sp in spans) { for (int i = sp.I0; i <= sp.I1; i++) fx[i] = dh[i]; for (int i = sp.I0 + 1; i < sp.I1; i++) lay[i] = true; }
                        }
                    }
                    // A connector between a deck's end and a tunnel mouth (StructureJoins): level at the joint height, not fitted to the cliff.
                    if (!tube && !tagged && startEnd && endEnd && connectorY.TryGetValue(way.Id, out var cy))
                        for (int i = 0; i < n; i++) fx[i] = cy;
                    // The mound (plan_20261212_embankment §3.2): the road is fitted to the ground plus its body's height, so it stands
                    // 0.3–0.5 m over flat land (0 for town streets); decks and tubes keep their fixed heights.
                    float mound = MoundOf(way);
                    if (mound > 0f) for (int i = 0; i < n; i++) g[i] += tube || tagged ? mound : mound * shadows.Body(way, S[i]);
                    if (MouthHeights.On && !tube && !tagged) for (int i = 0; i < n; i++) g[i] = MouthHeights.At(way.Id, S[i], g[i]);
                    net.Pieces.Add(piece); fixedH.Add(fx); target.Add(g); along.Add(arc); layered.Add(lay);
                    if (Over()) { Mark(); yield return null; sw.Restart(); }
                }
            }
            var approaches = BridgeTable.On ? BridgeApproaches(net.Pieces, target, fixedH, reach) : null;
            Phase(1);
            // ---- Border pins: both regions fit the way alone over the same raw window.
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var pc = net.Pieces[pi];
                for (int e = 0; e < 2; e++)
                {
                    if (e == 0 ? pc.StartsWayEnd : pc.EndsWayEnd) continue;
                    int i = e == 0 ? 0 : pc.Points.Count - 1;
                    if (!double.IsNaN(fixedH[pi][i])) continue;   // a deck or a tube: its own profile
                    fixedH[pi][i] = BorderPin(pc.Raw, pc.S[i], pc.Class, ground, approaches != null && approaches.TryGetValue(pc.Way, out var up) ? up : null, shadows);
                }
                if (Over()) { Mark(); yield return null; sw.Restart(); }
            }
            Phase(2);
            if (DeckNodes) { net.DecksJoined = JoinDecks(net, nodeCount, fixedH, out int left); net.DecksLeft = left; }
            // ---- The fit: variables (one per shared node), data, sequences, fixed values, ties.
            var fit = new NetworkFit();
            var dataTerms = new List<(int v, double g, double w)>(); var fixes = new List<(int v, double h)>(); var seqs = new List<(int[] v, double[] at, double l)>();
            var nodeVar = new Dictionary<long, int>(LongKeys.Comparer);
            var vars = new List<int[]>();
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var pc = net.Pieces[pi]; int n = pc.Points.Count;
                var v = new int[n];
                for (int i = 0; i < n; i++) v[i] = -1;
                pc.Shared = new List<(long, int)>();
                foreach (var (node, smp) in pc.Nodes)
                {
                    if (!nodeCount.TryGetValue(node, out var c) || c < 2) continue;
                    pc.Shared.Add((node, smp));
                    // A deck or a tube passes over / under whatever shares a node with it between its ends (another layer, not a junction).
                    if (layered[pi][smp]) continue;
                    if (!nodeVar.TryGetValue(node, out var nv)) nodeVar[node] = nv = fit.AddVariable();
                    if (v[smp] < 0) v[smp] = nv;
                }
                for (int i = 0; i < n; i++) if (v[i] < 0) v[i] = fit.AddVariable();
                vars.Add(v);
                var arc = along[pi]; var fx = fixedH[pi]; var g = target[pi];
                // Under a road bridge the road is held where the bridge's headroom was counted from (LineUnder): the fit of the whole network left 26 roads more than 0.7 m over that.
                Dictionary<int, double> held = null;
                if (HoldUnder && DeckShadows.On && pc.Tunnel == TunnelKind.None && !Bridges.IsBridgeTag(pc.Raw.Tags))
                    foreach (var (us, u, deck, on, dv) in shadows.Crossed(pc.Raw))
                    {
                        double sc = Station(pc.Raw, us, u);
                        if (sc < pc.S[0] || sc > pc.S[n - 1]) continue;
                        int at = 0; for (int i = 1; i < n; i++) if (math.abs(pc.S[i] - sc) < math.abs(pc.S[at] - sc)) at = i;
                        double y = LineUnder(pc.Raw, us, u, g[at]);
                        // The bridge stands where it is surveyed: the road goes down under it (DigMost at most: more is a line of another road).
                        if (Surveyed(deck) is (double[], double[]) dh)
                        {
                            double room = Interp(dh.Item1, dh.Item2, Station(deck, on, dv)) - RoadConstants.OverpassClearance - RoadConstants.DeckThickness;
                            if (room < y && y - room <= DigMost) y = room;
                        }
                        if ((held ??= new Dictionary<int, double>()).TryGetValue(at, out double was)) y = math.min(y, was); held[at] = y;
                    }
                for (int i = 0; i < n; i++)
                {
                    if (!double.IsNaN(fx[i])) { fixes.Add((v[i], fx[i])); continue; }
                    double len = ((i > 0 ? arc[i] - arc[i - 1] : 0) + (i + 1 < n ? arc[i + 1] - arc[i] : 0)) / 2;
                    if (held != null && held.TryGetValue(i, out double hy)) dataTerms.Add((v[i], hy, GroundWeight * math.max(len, 0.5) * HoldWeight)); else
                    dataTerms.Add((v[i], g[i], GroundWeight * math.max(len, 0.5)));
                }
                seqs.Add((v, arc, Lambda(pc.Class)));
                if (Over()) { Mark(); yield return null; sw.Restart(); }
            }
            ThroughJoints(net, vars, along, fixedH, seqs);
            var crowns = UnderpassCrowns(net, vars, fixedH);
            int varCount = fit.Count;
            IEnumerator Fill(NetworkFit f)
            {
                for (int k = 0; k < varCount; k++) f.AddVariable();
                for (int k = 0; k < dataTerms.Count; k++) { var d = dataTerms[k]; f.AddData(d.v, d.g, d.w); if ((k & 8191) == 8191 && Over()) yield return null; }
                foreach (var x in fixes) f.Fix(x.v, x.h);
                foreach (var q in seqs) f.AddSequence(q.v, q.at, q.l);
            }
            net.Samples = fit.Count;
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            Phase(3);
            var index = new SegIndex(net.Pieces);
            for (int pi = 0; pi < net.Pieces.Count; pi++) { index.AddPiece(pi); if ((pi & 63) == 63 && Over()) { Mark(); yield return null; sw.Restart(); } }
            var candidates = new List<(int s, int a, int b, double t)>();
            var beside = new List<(int piece, int by, int s, int a, int b, double t, double w)>();
            for (var ties = TieCandidates(net, index, vars, along, fixedH, candidates, beside, Over); ties.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            var pairs = new List<(int s, int a, int b, double t, double allow)>();
            for (var pr = PairCandidates(net, index, vars, fixedH, pairs, Over); pr.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            Phase(4);
            var looseEnds = LooseEnds(net, vars);
            // First without ties; then the junction plateaus: only samples already within TieMaxStep of the road they lie on (a road
            // on another level next to a junction — a terrace, a retaining wall — is not pulled onto it), and fitted again.
            fit = new NetworkFit();
            for (var fill = Fill(fit); fill.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            for (var solve = fit.SolveSteps(stepMs); solve.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            var x1 = fit.X;
            // Under a road bridge the road goes down until there is room, DigMost at most, as real underpasses are dug: the bridge took its height from the road's own line, and among other roads the fit left it higher
            // (Sinsenkrysset, Lysaker). Only the region's own fit changes, the bridge does not. Before the ties: paired carriageways and side roads are tied to the lowered road, not to where it was (they held it up: a dent for a dip).
            var digs = DigUnder ? DigTargets(net, vars, along, x1, shadows, fit) : null;
            if (digs != null && digs.Count > 0) { x1 = (double[])x1.Clone(); foreach (var (v, y, _) in digs) x1[v] = y; }
            var xp = PairedHeights(x1, pairs);   // the first fit with paired carriageways on one cross section: what the ties below lean on
            int tied = 0; var asked = xp;   // (which samples are tied is asked of these heights, before roads side by side settle)
            NetworkFit fit2 = null;
            // Roads side by side whose carriageways overlap are one surface: they settle on one height (Settle), then all that leans on them leans on that.
            if (TieAbreast && beside.Count > 0)
            {
                var before = xp; xp = (double[])xp.Clone(); var roads = new Joined(net, vars, along, xp.Length);
                // Not a road that is about to be lifted over a tube's crown (below), nor its ramp: it is on another level than it seems here (59.91059, 10.70850: 5 m of ramp were pulled down again).
                var lifted = new Dictionary<int, double>(); var rise = new Queue<int>(); foreach (var (cv, need) in crowns) if (need - x1[cv] > 0.5 && (!lifted.TryGetValue(cv, out double l0) || l0 < need - x1[cv])) { lifted[cv] = need - x1[cv]; rise.Enqueue(cv); }
                while (rise.Count > 0) { int v = rise.Dequeue(); for (int e = roads.Head[v]; e >= 0; e = roads.Next[e]) { int u = roads.To[e]; double rest = lifted[v] - 0.06 * roads.Len[e]; if (rest > 0.2 && (!lifted.TryGetValue(u, out double l1) || l1 < rest - 1e-6)) { lifted[u] = rest; rise.Enqueue(u); } } }
                if (lifted.Count > 0) beside.RemoveAll(c => lifted.ContainsKey(c.s) || lifted.ContainsKey(c.a) || lifted.ContainsKey(c.b));
                var met = Settle(xp, before, beside, pairs, fit);
                // From where the roads part the change fades along them at AbreastRamp: it did end there, and the road had a kink. Not past a fixed height.
                var left = new Dictionary<int, double>(); var queue = new SortedSet<(double d, int v)>();
                foreach (int v in met) { double d = xp[v] - before[v]; if (math.abs(d) >= 0.05) { left[v] = d; queue.Add((-math.abs(d), v)); } }
                // Twice: a side road that ends on a road that has moved goes with it (its tie would pull its last metres alone).
                for (int pass = 0; pass < 2; pass++)
                {
                if (pass == 1)
                    foreach (var c in candidates)
                    {
                        if (met.Contains(c.s) || fit.IsFixed(c.s) || roads.Held.Contains(c.s) || math.abs(asked[c.s] - math.lerp(asked[c.a], asked[c.b], c.t)) >= (looseEnds.Contains(c.s) ? TieEndStep : TieMaxStep)) continue;
                        double Moved(int v) => met.Contains(v) ? xp[v] - before[v] : left.TryGetValue(v, out double l) ? l : 0;
                        double d = math.lerp(Moved(c.a), Moved(c.b), c.t); if (math.abs(d) < 0.05 || left.TryGetValue(c.s, out double had) && math.abs(had) >= math.abs(d)) continue; left[c.s] = d; queue.Add((-math.abs(d), c.s));
                    }
                while (queue.Count > 0)
                {
                    var (_, v) = queue.Min; queue.Remove(queue.Min); double d = left[v];
                    for (int e = roads.Head[v]; e >= 0; e = roads.Next[e])
                    {
                        int u = roads.To[e]; double rest = math.abs(d) - AbreastRamp * roads.Len[e]; if (rest < 0.02 || met.Contains(u) || fit.IsFixed(u) || roads.Held.Contains(u)) continue;
                        if (left.TryGetValue(u, out double had)) { if (math.abs(had) >= rest) continue; queue.Remove((-math.abs(had), u)); }
                        left[u] = math.sign(d) * rest; queue.Add((-rest, u));
                    }
                }
                }
                var moved = new List<int>(met); foreach (int v in left.Keys) if (!met.Contains(v)) { xp[v] += left[v]; moved.Add(v); }
                // Where one of two paired carriageways climbs out like that, the other goes with it.
                if (left.Count > 0)
                    for (int round = 0; round < 20; round++)
                        foreach (var (c, a, b, t, allow) in pairs)
                        {
                            double other = math.lerp(xp[a], xp[b], t), off = xp[c] - PairTarget(xp[c], other, allow); if (math.abs(off) < 5e-3) continue;
                            bool fc = met.Contains(c) || fit.IsFixed(c), fa = met.Contains(a) || fit.IsFixed(a), fb = met.Contains(b) || fit.IsFixed(b); if (!fc) xp[c] -= off; if (!fa) xp[a] += off * (fc ? 1 : 0.5); if (!fb) xp[b] += off * (fc ? 1 : 0.5);
                        }
                moved.Sort(); KeepLaws(net, vars, before, xp, moved, pairs);
                foreach (int v in moved)
                {
                    if (fit.IsFixed(v)) continue;
                    if (fit2 == null) { fit2 = new NetworkFit(); for (var fill = Fill(fit2); fill.MoveNext();) { Mark(); yield return null; sw.Restart(); } }
                    fit2.AddData(v, xp[v], met.Contains(v) ? TieWeight : RampWeight); net.Abreasts++;
                }
            }
            foreach (var c in candidates)
            {
                if (math.abs(asked[c.s] - math.lerp(asked[c.a], asked[c.b], c.t)) >= (looseEnds.Contains(c.s) ? TieEndStep : TieMaxStep)) continue;
                if (fit2 == null) { fit2 = new NetworkFit(); for (var fill = Fill(fit2); fill.MoveNext();) { Mark(); yield return null; sw.Restart(); } }
                // One way, as the old conform: the minor road is pulled onto the major road's first-fit height there; the major road does
                // not move (coupling both ways let a ring of ties across a cluster carry the outranking roads 8 m under the ground:
                // Lillehammer w00, the E6 at Jernbanetorget).
                fit2.AddData(c.s, math.lerp(xp[c.a], xp[c.b], c.t), TieWeight);
                tied++;
            }
            // Paired carriageways: one cross section over both (RoadNetwork.Pairs.cs).
            foreach (var c in pairs)
            {
                if (fit2 == null) { fit2 = new NetworkFit(); for (var fill = Fill(fit2); fill.MoveNext();) { Mark(); yield return null; sw.Restart(); } }
                fit2.AddData(c.s, xp[c.s], TieWeight);
            }
            net.PairTies = pairs.Count;
            // A road over an underpass stays over the tube's crown (UnderpassCrowns): the tube took its roof from that road's ground, the
            // smooth fit can run under it (Lillehammer 2026-12-15, the E6 1.5 m under its hump, the service tube's crown 1.1 m through it).
            foreach (var (cv, need) in crowns)
            {
                if (x1[cv] >= need) continue;
                if (fit2 == null) { fit2 = new NetworkFit(); for (var fill = Fill(fit2); fill.MoveNext();) { Mark(); yield return null; sw.Restart(); } }
                fit2.AddData(cv, need, TieWeight);
            }
            if (digs != null)
                foreach (var (v, y, w) in digs)
                {
                    if (fit2 == null) { fit2 = new NetworkFit(); for (var fill = Fill(fit2); fill.MoveNext();) { Mark(); yield return null; sw.Restart(); } }
                    fit2.AddData(v, y, w); net.Dug++;
                }
            double fit1Ms = fit.Ms;
            if (fit2 != null)
            {
                fit = fit2;
                if (Over()) { Mark(); yield return null; sw.Restart(); }
                for (var solve = fit.SolveSteps(stepMs); solve.MoveNext();) { Mark(); yield return null; sw.Restart(); }
            }
            net.Ties = tied; net.TieCount = candidates.Count;
            Phase(5);
            net.FitMs = fit.Ms + (fit2 != null ? fit1Ms : 0); net.FitPartMs = fit.PartMs; net.FitStepMax = fit.StepMax; net.Separators = fit.Separators; net.Iterations = fit.Iterations; net.Residual = fit.Residual;
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var pc = net.Pieces[pi]; var v = vars[pi]; int n = v.Length;
                pc.Heights = new double[n];
                for (int i = 0; i < n; i++) pc.Heights[i] = fit.IsFixed(v[i]) ? fit.X[v[i]] : math.max(RoadGraph.MinGradeGround, fit.X[v[i]]);
            }
            StandAside(net);
            if (Over()) { Mark(); yield return null; sw.Restart(); }
            Phase(6);
            // ---- Covered flags (rank rule) and sight flags, from the region's own pieces.
            var nearA = new List<(int, int)>(256); var nearB = new List<(int, int)>(256);
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                for (var cv = Cover(net.Pieces[pi], index, nearA, nearB, Over); cv.MoveNext();) { Mark(); yield return null; sw.Restart(); }
                Sight(net.Pieces[pi], net.PublicJunctions);
                Banking.Compute(net.Pieces[pi], net.PublicJunctions);
                if (Over()) { Mark(); yield return null; sw.Restart(); }
            }
            Mark();
            net.WorkMs = work;
            stepTimes.Sort();
            if (stepTimes.Count > 0) { net.StepP95Ms = stepTimes[(int)(0.95 * (stepTimes.Count - 1))]; net.WorstStepNoGcMs = stepTimes[stepTimes.Count - 1]; }
            // Build-only data: the node counts, the public junctions and every OSM node's sample are not kept in the player (phone
            // memory, 2026-12-17); the editor's surveys read them (RoadGraph.RefreshView).
            if (!UnityEngine.Application.isEditor) { net.NodeCount = null; net.PublicJunctions = null; foreach (var pc in net.Pieces) pc.Nodes = null; }
            done(net);
        }

        /// <summary>
        /// The curvature term across way joints (2026-12-10, owner at Vallaviktunnelen, Granvin: "a huge jump in the road"): each piece
        /// is its own sequence in the fit, so where one way ends and the next begins (a tunnel portal, a bridge end, a road split
        /// where its speed limit changes) nothing tied their grades: the 20 m way out of the portal fell 7.8 m (39 %) from the tube's
        /// fixed floor to the ground. Where two pieces end at one OSM node on one height variable and run on through it (outward
        /// directions within <see cref="RoadGraph.ChainMaxTurnDeg"/> of opposite), one more second difference joins them over the
        /// node, with the gentler class's λ; a side road ending at a junction (turning off) stays as it was.
        /// </summary>
        static void ThroughJoints(RoadNetwork net, List<int[]> vars, List<double[]> along, List<double[]> fixedH, List<(int[] v, double[] at, double l)> seqs)
        {
            // A deck or a tube steeper than the law at its end is a wrong height: the road that goes on does not take its slope over. (A bridge way of 3 m that fell 3.4 m threw Ring 3 33 m down, and the other carriageway half way after it;
            // 59.94733, 10.72237, 31 December 2026.)
            bool Wrong(int pi, (int end, int next, double len, double2 dir) e)
                => SteepEndsCut && !double.IsNaN(fixedH[pi][e.end]) && !double.IsNaN(fixedH[pi][e.next]) && math.abs(fixedH[pi][e.next] - fixedH[pi][e.end]) > 1.5 * RoadLaws.MaxSlope(RoadLaws.RankOf(net.Pieces[pi].Raw.Tags)) * e.len;
            var ends = new Dictionary<long, List<(int pi, bool start)>>(LongKeys.Comparer);
            void Add(long k, int pi, bool start) { if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<(int, bool)>(2); l.Add((pi, start)); }
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var pc = net.Pieces[pi];
                if (pc.Points.Count < 2) continue;
                if (pc.StartsWayEnd) Add(RoadGraph.NodeKey(pc.Raw.Nodes[0]), pi, true);
                if (pc.EndsWayEnd) Add(RoadGraph.NodeKey(pc.Raw.Nodes[pc.Raw.Nodes.Count - 1]), pi, false);
            }
            double through = -math.cos(math.radians(RoadGraph.ChainMaxTurnDeg));
            // The end sample and the first sample at least a metre in from it.
            (int end, int next, double len, double2 dir) End(int pi, bool start)
            {
                var arc = along[pi]; int n = arc.Length, e = start ? 0 : n - 1, step = start ? 1 : -1, k = e + step;
                while (k + step >= 0 && k + step < n && math.abs(arc[k] - arc[e]) < 1) k += step;
                var p = net.Pieces[pi].Points;
                return (e, k, math.abs(arc[k] - arc[e]), math.normalizesafe(p[k] - p[e]));
            }
            foreach (var list in ends.Values)
                for (int a = 0; a < list.Count; a++)
                    for (int b = a + 1; b < list.Count; b++)
                    {
                        var (pa, sa) = list[a]; var (pb, sb) = list[b];
                        if (pa == pb && sa == sb) continue;
                        var ea = End(pa, sa); var eb = End(pb, sb);
                        if (vars[pa][ea.end] != vars[pb][eb.end] || ea.len < 1e-3 || eb.len < 1e-3 || math.dot(ea.dir, eb.dir) > through || Wrong(pa, ea) || Wrong(pb, eb)) continue;
                        seqs.Add((new[] { vars[pa][ea.next], vars[pa][ea.end], vars[pb][eb.next] }, new[] { 0, ea.len, ea.len + eb.len },
                            math.min(Lambda(net.Pieces[pa].Class), Lambda(net.Pieces[pb].Class))));
                    }
        }

        /// <summary>A/B switches for previews, scans and tests: false lets a short deck fall to the ground at any slope, and the road beyond take that slope over (before 2026-12-31).</summary>
        public static bool SteepEndsRaised = true, SteepEndsCut = true, SagsRaised = true;
        /// <summary>How far (m) along the road beyond a deck's end its climb is looked at, and how much (m) the end is raised over its ground at most.</summary>
        const double SagLook = 60, SagMost = 8;
        /// <summary>Only from this kink (m per metre) on, twice what the law allows: at every smaller dip decks were raised up under other bridges (room under 4.7 m: 8 -> 17 places in a tenth of the country).</summary>
        const double SagKink = 0.25;
        /// <summary>The height of a deck's end on the <paramref name="ground"/>, <paramref name="len"/> m from its other end at <paramref name="held"/>: the ground's, or as near to it as the slope <paramref name="law"/> allows. NaN: as the deck's own rules have it.</summary>
        public static double DeckEndY(double held, double ground, double len, double law)
        {
            if (!SteepEndsRaised || math.abs(ground - held) <= law * len) return double.NaN;
            return held + math.sign(ground - held) * math.clamp(len / 30, 0.5, 0.9) * law * len;   // (a short one half the law: the road beyond has to come down from there too; a long one comes down itself: Schweigaards gate, 59.91196, 10.75609, lay 1.7 m too high)
        }

        internal static double Interp(double[] st, double[] h, double s)
        {
            int n = st.Length;
            if (s <= st[0]) return h[0];
            if (s >= st[n - 1]) return h[n - 1];
            int lo = 0, hi = n - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (st[mid] <= s) lo = mid; else hi = mid; }
            double t = (s - st[lo]) / math.max(1e-9, st[hi] - st[lo]);
            return math.lerp(h[lo], h[hi], t);
        }

        /// <summary>
        /// The way's raw polyline cut where it crosses a region border: each piece's region, points (the raw nodes inside plus the
        /// crossing points at its ends), raw index per point (−1 for a crossing point), raw stations, and whether its ends are the
        /// way's ends. Every stretch between crossings belongs to the region of its middle, so a node exactly on a border cuts too.
        /// </summary>
        static List<(RegionKey region, List<double2> pts, List<int> idx, List<double> st, bool startEnd, bool endEnd)> Cut(List<double2> raw, double[] rawSt)
        {
            double size = RegionKey.Size;
            var result = new List<(RegionKey, List<double2>, List<int>, List<double>, bool, bool)>();
            List<double2> pts = null; List<int> idx = null; List<double> st = null; RegionKey cur = default;
            var ts = new List<double>(6);
            int last = raw.Count - 1;
            for (int i = 0; i < last; i++)
            {
                double2 a = raw[i], b = raw[i + 1];
                if (math.distancesq(a, b) < 1e-12) continue;
                ts.Clear(); ts.Add(0);
                for (int k = (int)math.floor(math.min(a.x, b.x) / size) + 1; k <= (int)math.floor(math.max(a.x, b.x) / size); k++)
                { double t = (k * size - a.x) / (b.x - a.x); if (t > 1e-9 && t < 1 - 1e-9) ts.Add(t); }
                for (int k = (int)math.floor(math.min(a.y, b.y) / size) + 1; k <= (int)math.floor(math.max(a.y, b.y) / size); k++)
                { double t = (k * size - a.y) / (b.y - a.y); if (t > 1e-9 && t < 1 - 1e-9) ts.Add(t); }
                ts.Sort(); ts.Add(1);
                double segLen = rawSt[i + 1] - rawSt[i];
                for (int q = 0; q + 1 < ts.Count; q++)
                {
                    double t0 = ts[q], t1 = ts[q + 1];
                    if (t1 - t0 < 1e-12) continue;
                    var region = RegionKey.Of(a + (b - a) * ((t0 + t1) / 2));
                    if (pts == null || !region.Equals(cur))
                    {
                        // A new piece starts here: at the way's start, at a raw node on a border, or at a crossing point.
                        var p0 = a + (b - a) * t0; int i0 = t0 == 0 ? i : -1; double s0 = rawSt[i] + segLen * t0;
                        if (pts != null)
                        {
                            if (t0 > 0) { pts.Add(p0); idx.Add(i0); st.Add(s0); }   // at a raw node the piece already ends there
                            result.Add((cur, pts, idx, st, idx[0] == 0, false));
                        }
                        pts = new List<double2> { p0 }; idx = new List<int> { i0 }; st = new List<double> { s0 }; cur = region;
                    }
                    if (t1 < 1) continue;   // the crossing point after this stretch is added when the next piece starts
                    pts.Add(b); idx.Add(i + 1); st.Add(rawSt[i + 1]);
                }
            }
            if (pts != null && pts.Count >= 2) result.Add((cur, pts, idx, st, idx[0] == 0, idx[idx.Count - 1] == last));
            return result;
        }

        /// <summary>
        /// The plan line resampled per section between consecutive anchors (<see cref="ProfileGrader.ResampleEven"/>, 5 m): every
        /// anchor (a shared node, a border point, an end) is a sample. Fills the sample index of each anchor.
        /// </summary>
        static List<double2> ResampleSections(List<double2> plan, List<(int raw, int plan)> anchors, out List<int> anchorSample)
        {
            anchorSample = new List<int>(anchors.Count);
            var o = new List<double2>(plan.Count * 2);
            // Anchors in plan order, one per plan index (the last one kept: the piece's end).
            var kept = new List<(int raw, int plan)>(anchors.Count);
            foreach (var an in anchors)
            {
                if (kept.Count > 0 && an.plan <= kept[kept.Count - 1].plan) { if (an.raw == anchors[anchors.Count - 1].raw && kept.Count > 1) kept[kept.Count - 1] = an; continue; }
                kept.Add(an);
            }
            anchors.Clear(); anchors.AddRange(kept);
            o.Add(plan[anchors[0].plan]);
            anchorSample.Add(0);
            var sub = new List<double2>();
            for (int a = 0; a + 1 < anchors.Count; a++)
            {
                sub.Clear();
                for (int i = anchors[a].plan; i <= anchors[a + 1].plan; i++) sub.Add(plan[i]);
                var r = ProfileGrader.ResampleEven(sub, ProfileGrader.SampleStep);
                for (int k = 1; k < r.Count; k++) o.Add(r[k]);
                anchorSample.Add(o.Count - 1);
            }
            o.TrimExcess();   // sized for the dense plan (2 × its points), kept for the network's life: ~12 × the samples (115 MB in Oslo; iPhone 2026-12-16)
            return o;
        }

        /// <summary>Raw polyline every 5 m of raw arc length (and its end), with those stations.</summary>
        static (List<double2> pts, double[] st) RawResample(List<double2> raw)
        {
            var pts = ProfileGrader.ResampleEven(raw, ProfileGrader.SampleStep);
            double len = 0; for (int i = 1; i < raw.Count; i++) len += math.distance(raw[i], raw[i - 1]);
            var st = new double[pts.Count];
            for (int i = 0; i < pts.Count; i++) st[i] = math.min(i * ProfileGrader.SampleStep, len);
            st[pts.Count - 1] = len;
            return (pts, st);
        }

        /// <summary>A deck end joins a tunnel mouth over connector ways of at most this total length (m; Hardangerbrua: 13 and 15 m).</summary>
        public const double JoinReach = 60;
        /// <summary>A joint is decided (<see cref="StructureJoins"/>) only where the ground at the deck's end and at the portal differ by more than
        /// this grade over the link (N100: 8 % is steep for a main road; the join survey's kink threshold) ...</summary>
        public const double JoinGrade = 0.08;
        /// <summary>... over at least this run (m): a deck straight into a portal (no link) is judged over 5 m.</summary>
        public const double JoinMinRun = 5;
        /// <summary>A/B switch for previews and tests: false grades a deck's ends from the ground at its end nodes (before 2026-12-18).</summary>
        public static bool StructureJoinsOn = true;

        /// <summary>
        /// Where a bridge deck runs into a tunnel mouth (owner 2026-12-18, Hardangerbrua: "tunnel has opening high above bridge", "the bridge
        /// seems to be placed too low"). Rule: where two structures meet, directly or over a short connector, one height holds at the joint
        /// and the chain deck → connector → tube has no step. Before, each took its own ground: the deck's ends the 20 m DTM at its end
        /// nodes (Hardangerbrua 31.8 / 57.7 m: the cliff averaged with the fjord), the tube's portals the DTM a little way into the rock
        /// (50.3 / 69.4 m); the 13–15 m OSM connectors between them climbed 12–19 m and the portals stood over the deck at both ends. Over
        /// the bundle 217 bridge ends run into a portal (176 over a connector), the two DTM heights a median 6.7 m apart (133 over 5 m).
        /// The joint height: NVDB 69's surveyed road height at the portal where there is one (<see cref="NvdbTubes.PortalHeight"/>, within
        /// [ground − 40, ground + 5]: Hardangerbrua 52.05 / 50.6 m), else the lowest of the deck's graded end, the ground at the portal and the
        /// portal's own height (against NVDB at the 113 joins that have it, the deck end's ground is a median 3.5 m off, the portal's 6.4 m).
        /// A joint is decided only where the old heights (<paramref name="deckEndHeight"/>, <paramref name="portalHeight"/>) are steep apart
        /// (<see cref="JoinGrade"/>).
        /// From every deck end node in <paramref name="deckEnds"/>: a tube way's end reached at the node itself or over ways that are neither
        /// tube nor tagged bridge, through nodes where only two ways meet, within <see cref="JoinReach"/>. Returns per deck end node the
        /// joint height, per connector way passed the same, and per portal node the height the tube's portal is pinned to.
        /// </summary>
        internal static (Dictionary<long, double> joinY, Dictionary<long, double> connectorY, Dictionary<long, double> portalPin) StructureJoins(IEnumerable<long> deckEnds,
            Dictionary<long, List<(RoadWay way, bool start)>> wayEnds, Dictionary<long, int> nodeCount, Func<Utm33, float> ground, NvdbTubes nvdb,
            Func<long, double> portalHeight = null, Func<long, double> deckEndHeight = null, Dictionary<long, Utm33> portalAt = null, Dictionary<long, long> endOf = null, Dictionary<long, long> linkOf = null)
        {
            var joinY = new Dictionary<long, double>(LongKeys.Comparer); var connectorY = new Dictionary<long, double>(LongKeys.Comparer);
            var portalPin = new Dictionary<long, double>(LongKeys.Comparer);
            if (!StructureJoinsOn) return (joinY, connectorY, portalPin);
            var path = new List<long>();
            foreach (long end in deckEnds)
            {
                if (!wayEnds.TryGetValue(end, out var atEnd) || atEnd.Count == 0) continue;
                var endP = atEnd[0].start ? atEnd[0].way.Nodes[0] : atEnd[0].way.Nodes[atEnd[0].way.Nodes.Count - 1];
                path.Clear();
                long at = end; double len = 0; RoadWay from = null; Utm33? portal = null;
                for (int hop = 0; hop <= 4; hop++)
                {
                    if (!wayEnds.TryGetValue(at, out var ends)) break;
                    var tubeEnd = ends.Find(e => Tunnels.KindOf(e.way.Tags) == TunnelKind.Tube);
                    if (tubeEnd.way != null) { portal = tubeEnd.start ? tubeEnd.way.Nodes[0] : tubeEnd.way.Nodes[tubeEnd.way.Nodes.Count - 1]; break; }
                    if (!nodeCount.TryGetValue(at, out var c) || c != 2 || ends.Count != 2) break;
                    var (next, start) = from == null ? (Bridges.IsBridgeTag(ends[0].way.Tags) ? ends[1] : ends[0]) : (ends[0].way == from ? ends[1] : ends[0]);
                    if (next == from || Tunnels.KindOf(next.Tags) != TunnelKind.None || Bridges.IsBridgeTag(next.Tags)) break;
                    for (int i = 1; i < next.Nodes.Count; i++) len += math.distance(new double2(next.Nodes[i].E, next.Nodes[i].N), new double2(next.Nodes[i - 1].E, next.Nodes[i - 1].N));
                    if (len > JoinReach) break;
                    path.Add(next.Id); from = next;
                    at = RoadGraph.NodeKey(start ? next.Nodes[next.Nodes.Count - 1] : next.Nodes[0]);
                }
                if (!portal.HasValue) continue;
                long pk = RoadGraph.NodeKey(portal.Value);
                double gp = math.max(RoadGraph.MinGradeGround, ground(portal.Value)), gd = math.max(RoadGraph.MinGradeGround, ground(endP));
                // The portal's height by the tube's own rules (else its ground), and the deck's end on its ground: a joint is decided only
                // where those are further apart than JoinGrade over the link (at least JoinMinRun). Elsewhere the fit already joins them
                // (Vålerengtunnelen's 57 m ramps, 1.9 / 2.8 m; a deck straight into a portal shares the node's ground), and pinning the
                // portal there only moved a tube that was right (Oslo 2026-12-18: tube gaps in Operatunnelen).
                double yp = portalHeight != null && !double.IsNaN(portalHeight(pk)) ? portalHeight(pk) : gp;
                if (deckEndHeight != null && !double.IsNaN(deckEndHeight(end))) gd = deckEndHeight(end);
                if (math.abs(yp - gd) <= JoinGrade * math.max(len, JoinMinRun) && !portalPin.ContainsKey(pk)) continue;
                double y;
                if (portalPin.TryGetValue(pk, out var known)) y = known;   // two decks into one portal: the first one's
                else
                {
                    y = math.min(gd, math.min(gp, yp));
                    if (nvdb != null && Tunnels.NvdbPortalHeights)
                    {
                        double z = nvdb.PortalHeight(new double2(portal.Value.E, portal.Value.N));
                        if (!double.IsNaN(z) && z <= gp + Tunnels.NvdbPortalAbove && z >= gp - Tunnels.NvdbPortalBelow) y = z;
                    }
                    portalPin[pk] = y;
                }
                joinY[end] = y;
                foreach (long w in path) connectorY[w] = y;
                if (portalAt != null) { portalAt[pk] = portal.Value; endOf[end] = pk; foreach (long w in path) linkOf[w] = pk; }
            }
            return (joinY, connectorY, portalPin);
        }

        /// <summary>A way's segments into the <see cref="UnderCell"/> cells their boxes touch.</summary>
        internal static void IntoGrid(Dictionary<(int, int), List<(RoadWay, int)>> grid, RoadWay way)
        {
            for (int i = 0; i + 1 < way.Nodes.Count; i++)
                for (int gx = (int)math.floor(math.min(way.Nodes[i].E, way.Nodes[i + 1].E) / UnderCell); gx <= (int)math.floor(math.max(way.Nodes[i].E, way.Nodes[i + 1].E) / UnderCell); gx++)
                    for (int gy = (int)math.floor(math.min(way.Nodes[i].N, way.Nodes[i + 1].N) / UnderCell); gy <= (int)math.floor(math.max(way.Nodes[i].N, way.Nodes[i + 1].N) / UnderCell); gy++)
                    {
                        if (!grid.TryGetValue((gx, gy), out var l)) grid[(gx, gy)] = l = new List<(RoadWay, int)>(4);
                        l.Add((way, i));
                    }
        }

        /// <summary>The roads of <paramref name="grid"/> (<see cref="IntoGrid"/>), the railways and the paths over a tube without a node in common at its ends (Tunnels.NetworkProfiles keeps its
        /// roof under them): its station, the ground there and the reach; null for none.</summary>
        internal static List<(double s, double ground, double reach)> RoadsOver(RoadWay tube, Dictionary<(int, int), List<(RoadWay, int)>> grid, List<RoadWay> rails, List<RoadWay> paths, Func<Utm33, float> ground)
        {
            var line = new List<double2>(tube.Nodes.Count); foreach (var p in tube.Nodes) line.Add(new double2(p.E, p.N));
            var st = new double[line.Count]; for (int i = 1; i < line.Count; i++) st[i] = st[i - 1] + math.distance(line[i], line[i - 1]);
            var ends = new HashSet<long> { RoadGraph.NodeKey(tube.Nodes[0]), RoadGraph.NodeKey(tube.Nodes[tube.Nodes.Count - 1]) };
            List<(double, double, double)> l = null;
            if (grid != null)
            {
                var near = new List<(RoadWay, int)>();
                for (int i = 0; i + 1 < line.Count; i++)
                    for (int gx = (int)math.floor(math.min(line[i].x, line[i + 1].x) / UnderCell); gx <= (int)math.floor(math.max(line[i].x, line[i + 1].x) / UnderCell); gx++)
                        for (int gy = (int)math.floor(math.min(line[i].y, line[i + 1].y) / UnderCell); gy <= (int)math.floor(math.max(line[i].y, line[i + 1].y) / UnderCell); gy++)
                            if (grid.TryGetValue((gx, gy), out var at)) near.AddRange(at);
                l = Bridges.UnderPasses(line, st, ends, near, ground, 0f);
            }
            // Railways and paths over an underpass too (RC7): they are not in the road network.
            var above = LinesAcross(tube, rails, paths);
            if (above.Count > 0)
            {
                var extra = Bridges.UnderPasses(line, st, ends, above, ground);
                if (extra.Count > 0) { l ??= new List<(double, double, double)>(); l.AddRange(extra); }
            }
            return l;
        }

        /// <summary>The bridge ways of <paramref name="ways"/> that can meet a tube over a short link (an end within <see cref="JoinReach"/> of a tube's end), with the ways their decks go on in.</summary>
        internal static HashSet<RoadWay> DecksByTubes(IReadOnlyList<RoadWay> ways, IReadOnlyList<RoadWay> tubeContext)
        {
            var ends = new List<double2>(); double2 P(RoadWay w, bool start) { var p = w.Nodes[start ? 0 : w.Nodes.Count - 1]; return new double2(p.E, p.N); }
            foreach (var l in new[] { ways, tubeContext })
                if (l != null) foreach (var w in l) if (w?.Nodes != null && w.Nodes.Count > 1 && Tunnels.KindOf(w.Tags) == TunnelKind.Tube) { ends.Add(P(w, true)); ends.Add(P(w, false)); }
            var decks = new List<RoadWay>(); foreach (var w in ways) if (w?.Nodes != null && w.Nodes.Count > 1 && Tunnels.KindOf(w.Tags) != TunnelKind.Tube && Bridges.IsBridgeTag(w.Tags)) decks.Add(w);
            var found = new HashSet<RoadWay>(); var nodes = new HashSet<long>(LongKeys.Comparer);
            void Take(RoadWay w) { found.Add(w); foreach (bool e in new[] { true, false }) nodes.Add(RoadGraph.NodeKey(w.Nodes[e ? 0 : w.Nodes.Count - 1])); }
            foreach (var w in decks) if (ends.Exists(e => math.distance(e, P(w, true)) <= JoinReach || math.distance(e, P(w, false)) <= JoinReach)) Take(w);
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var w in decks) if (!found.Contains(w) && (nodes.Contains(RoadGraph.NodeKey(w.Nodes[0])) || nodes.Contains(RoadGraph.NodeKey(w.Nodes[w.Nodes.Count - 1])))) { Take(w); grew = true; }
            }
            return found;
        }

        /// <summary>
        /// The chain of tagged bridge ways <paramref name="way"/> is part of, in order along the chain, each with whether it runs against
        /// it: ways joined end to end at a node where only those two ways meet (<paramref name="nodeCount"/> 2). A deck split into ways
        /// (Lillehammer 2026-12-15, the E6 over the Mesna junction's ramps: four ways) is graded as one deck; graded way by way, the way
        /// over the ramps was lifted for headroom and its neighbours were not: a 4.6 m step at each joint. One way alone: itself.
        /// </summary>
        internal static List<(RoadWay way, bool rev)> DeckChain(RoadWay way, Dictionary<long, List<RoadWay>> deckEnds, Dictionary<long, int> nodeCount)
        {
            var seen = new HashSet<long>(LongKeys.Comparer) { way.Id };
            RoadWay Next(RoadWay w, long at)
            {
                if (!deckEnds.TryGetValue(at, out var l) || l.Count != 2 || !nodeCount.TryGetValue(at, out var c) || c != 2) return null;
                var o = l[0] == w ? l[1] : l[0];
                return seen.Add(o.Id) ? o : null;
            }
            long First(RoadWay w, bool rev) => RoadGraph.NodeKey(rev ? w.Nodes[w.Nodes.Count - 1] : w.Nodes[0]);
            long Last(RoadWay w, bool rev) => RoadGraph.NodeKey(rev ? w.Nodes[0] : w.Nodes[w.Nodes.Count - 1]);
            var chain = new List<(RoadWay, bool)> { (way, false) };
            for (var (w, rev) = (way, false); ;)
            {
                long k = Last(w, rev); var o = Next(w, k);
                if (o == null) break;
                rev = RoadGraph.NodeKey(o.Nodes[0]) != k; w = o; chain.Add((w, rev));
            }
            for (var (w, rev) = (way, false); ;)
            {
                long k = First(w, rev); var o = Next(w, k);
                if (o == null) break;
                rev = RoadGraph.NodeKey(o.Nodes[o.Nodes.Count - 1]) != k; w = o; chain.Insert(0, (w, rev));
            }
            return chain;
        }

        /// <summary>
        /// A split on the bridge: a node where three or more tagged bridge ways end and no other way meets (Oslo 2026-12-20, Ring 3
        /// Storoveien at Sinsen: one way ends where the trunk and a slip road both start). Graded way by way, the decks ended there up to
        /// 3.3 m apart and the car met a 70 % ramp; they now all end at the split's one height (BuildSteps: SplitY).
        /// </summary>
        internal static bool DeckSplit(long k, Dictionary<long, List<RoadWay>> deckEnds, Dictionary<long, int> nodeCount)
            => deckEnds.TryGetValue(k, out var l) && l.Count >= 3 && nodeCount.TryGetValue(k, out var c) && c == l.Count;

        /// <summary>Steepest a deck between two splits on the bridge may run (<see cref="SplitHeights"/>).</summary>
        internal const double SplitGrade = 0.05;
        /// <summary>A deck shorter than this (m) from a split to the bank climbs at most <see cref="LandGrade"/>: the split is raised.</summary>
        internal const double ShortDeck = 60, LandGrade = 0.07;

        /// <summary>
        /// The heights of the splits on the bridge (<see cref="DeckSplit"/>) from each split's own height <paramref name="own"/> (the highest
        /// deck end there): along every deck chain (<see cref="DeckChain"/>) from one split to another, the lower is raised to the higher
        /// minus <see cref="SplitGrade"/> × the chain's length, until nothing changes (heights only rise: it ends, in any order).
        /// </summary>
        /// <param name="landEnd">the height of a deck's end that is no split: a split less than <see cref="ShortDeck"/> before it is raised towards it too (Breivikskiftet bru:
        /// 24 m from the split up to the bank, 13 %); null: only splits count.</param>
        internal static Dictionary<long, double> SplitHeights(Dictionary<long, double> own, Dictionary<long, List<RoadWay>> deckEnds, Dictionary<long, int> nodeCount, Func<long, double> landEnd = null)
        {
            var y = new Dictionary<long, double>(own, LongKeys.Comparer);
            var edges = new List<(long a, long b, double len)>();
            var seen = new HashSet<long>(LongKeys.Comparer);
            foreach (var k in own.Keys)
                foreach (var w in deckEnds[k])
                {
                    if (seen.Contains(w.Id)) continue;
                    var chain = DeckChain(w, deckEnds, nodeCount);
                    double len = 0;
                    foreach (var (cw, _) in chain)
                    {
                        seen.Add(cw.Id);
                        for (int i = 1; i < cw.Nodes.Count; i++) len += math.distance(new double2(cw.Nodes[i].E, cw.Nodes[i].N), new double2(cw.Nodes[i - 1].E, cw.Nodes[i - 1].N));
                    }
                    var (f, fr) = chain[0]; var (l, lr) = chain[chain.Count - 1];
                    long a = RoadGraph.NodeKey(fr ? f.Nodes[f.Nodes.Count - 1] : f.Nodes[0]), b = RoadGraph.NodeKey(lr ? l.Nodes[0] : l.Nodes[l.Nodes.Count - 1]);
                    if (a != b && y.ContainsKey(a) && y.ContainsKey(b)) edges.Add((a, b, len));
                    else if (landEnd != null && len < ShortDeck && y.ContainsKey(a) != y.ContainsKey(b))
                    {
                        long split = y.ContainsKey(a) ? a : b; double land = landEnd(split == a ? b : a);
                        if (!double.IsNaN(land)) y[split] = math.max(y[split], land - LandGrade * len);
                    }
                }
            for (bool changed = edges.Count > 0; changed;)
            {
                changed = false;
                foreach (var (a, b, len) in edges)
                {
                    double ya = y[a], yb = y[b], d = SplitGrade * len;
                    if (ya < yb - d - 1e-6) { y[a] = yb - d; changed = true; }
                    else if (yb < ya - d - 1e-6) { y[b] = ya - d; changed = true; }
                }
            }
            return y;
        }

        /// <summary>
        /// Samples of roads crossing over a tube between its portals (no node shared with the tube) and the height each must keep: the tube's
        /// floor there + its crown + <see cref="Tunnels.UnderpassRoof"/>. The tube's roof is set from the road's natural ground
        /// (Tunnels.NetworkProfiles <c>over</c>), but the fit may lay the road under that ground; the fit then lifts those samples (one way:
        /// the tube does not move). Per fitted variable, the largest need.
        /// </summary>
        static List<(int v, double need)> UnderpassCrowns(RoadNetwork net, List<int[]> vars, List<double[]> fixedH)
        {
            var need = new Dictionary<int, double>();
            for (int ti = 0; ti < net.Pieces.Count; ti++)
            {
                var t = net.Pieces[ti];
                if (t.Tunnel != TunnelKind.Tube || t.Points.Count < 2) continue;
                double reach = RoadConstants.TunnelHalf(t.Spec.Half, t.Spec.Tube) + RoadConstants.TunnelWallThick, crown = RoadConstants.TunnelCrown(t.Spec.Half, t.Spec.Tube) + Tunnels.UnderpassRoof;
                var tubeNodes = new HashSet<long>(LongKeys.Comparer);
                foreach (var p in t.Raw.Nodes) tubeNodes.Add(RoadGraph.NodeKey(p));
                double len = 0; for (int i = 1; i < t.Points.Count; i++) len += math.distance(t.Points[i], t.Points[i - 1]);
                for (int oi = 0; oi < net.Pieces.Count; oi++)
                {
                    var o = net.Pieces[oi];
                    if (o.Tunnel != TunnelKind.None || o.Way == t.Way) continue;
                    if (o.Max.x < t.Min.x - reach || o.Min.x > t.Max.x + reach || o.Max.y < t.Min.y - reach || o.Min.y > t.Max.y + reach) continue;
                    bool joins = false;
                    foreach (var p in o.Raw.Nodes) if (tubeNodes.Contains(RoadGraph.NodeKey(p))) { joins = true; break; }
                    if (joins) continue;
                    for (int k = 0; k < o.Points.Count; k++)
                    {
                        if (!double.IsNaN(fixedH[oi][k])) continue;
                        var p = o.Points[k];
                        double best = double.PositiveInfinity, floor = 0, at = 0, run = 0;
                        for (int i = 0; i + 1 < t.Points.Count; i++)
                        {
                            double2 a = t.Points[i], ab = t.Points[i + 1] - a; double l2 = math.lengthsq(ab);
                            double u = l2 > 1e-9 ? math.saturate(math.dot(p - a, ab) / l2) : 0, d = math.distance(p, a + u * ab);
                            if (d < best) { best = d; floor = math.lerp(fixedH[ti][i], fixedH[ti][i + 1], u); at = run + u * math.sqrt(l2); }
                            run += math.sqrt(l2);
                        }
                        // Over the tube between its portals (not on the approach beyond a portal: that road meets the tube there).
                        if (best > reach || at < 1 && t.StartsWayEnd || at > len - 1 && t.EndsWayEnd) continue;
                        int v = vars[oi][k];
                        need[v] = need.TryGetValue(v, out var h) ? math.max(h, floor + crown) : floor + crown;
                    }
                }
            }
            var list = new List<(int, double)>(need.Count);
            foreach (var kv in need) list.Add((kv.Key, kv.Value));
            return list;
        }

        /// <summary>Where no pier may stand, for a deck that has piers to move (null: none, or nothing under it).</summary>
        static bool[] Taken(bool[] pier, Func<int, bool> blocked)
        {
            if (blocked == null || Array.IndexOf(pier, true) < 0) return null;
            var no = new bool[pier.Length]; for (int i = 0; i < no.Length; i++) no[i] = blocked(i); return no;
        }

        /// <summary>Per sample, the direction of the pier wall there (Bridges.PierAxis; null without piers or lines under the deck).</summary>
        static double2[] PierAxes(List<double2> pts, bool[] pier, List<(double2, double2, double)> under)
        {
            if (under == null || under.Count == 0) return null;
            double2[] axes = null;
            for (int i = 0; i < pts.Count; i++)
            {
                if (!pier[i]) continue;
                var t = math.normalizesafe(pts[math.min(i + 1, pts.Count - 1)] - pts[math.max(i - 1, 0)]);
                (axes ??= new double2[pts.Count])[i] = Bridges.PierAxis(pts[i], t, under);
            }
            return axes;
        }

        /// <summary>
        /// A portal node shared by two tube ways (OSM's two one-way halves of one tube leaving the open road at one node: Nibetunnelen, Rv 523,
        /// owner 2026-12-19 "entry seems to be somewhat blocked") keeps the drawn portal on that node: <see cref="PortalAt"/> moved each half's
        /// portal in on its own (the east-bound 20 m, the west-bound 17 m), where the halves have already diverged, and the west-bound tube's
        /// face and wall stood across the east-bound lane. On the node both halves start from one point and one opening. A/B switch for
        /// previews and tests: false moves each half's portal on its own (before).
        /// </summary>
        public static bool SharedMouthOnNode = true;

        /// <summary>Over the tube at its drawn portal the ground stands at least this many tube heights (crown) over the floor + crown.</summary>
        public const double PortalCoverCrowns = 1;
        /// <summary>A drawn portal moves at most this far (m) in from the way's end; at least <see cref="PortalKeepTube"/> m of tube stays.</summary>
        public const double PortalShiftMax = 60, PortalKeepTube = 20;
        /// <summary>Less than this (m) in from OSM's end the surveyed mouth and OSM's are the same.</summary>
        public const double PortalInMin = 8;

        /// <summary>
        /// How many samples from a tube piece's end (<paramref name="fromEnd"/>: its last end) are drawn as an open road before the portal; 0 keeps the OSM end.
        /// The ground's answer: the first sample whose ground stands a tube height (<see cref="PortalCoverCrowns"/>) over the crown, if within
        /// <see cref="PortalShiftMax"/> m. Åtunnelen, E10 in Lofoten (owner 2026-12-16: "needs to be more aligned with the mountain"): the OSM tube
        /// starts 10–30 m before the slope, and the portal stood proud of it with the tube under 1–2 m of ground. The floor heights are kept
        /// (fixed), so the opened stretch is a cut down to the road.
        /// <para>Where NVDB says where the tube begins (<paramref name="surveyed"/> m in, −1 unknown; TubeTags.MouthIn; owner 2026-12-23, the entrances in
        /// the right place): further in than that, the portal goes there when the ground had no answer (a mountain in the 20 m DTM where NVDB has open road
        /// would be dug out: a pit). Further out (<see cref="OutToSurvey"/>), it goes out to there, but only as far as the crown stays under the ground.</para>
        /// </summary>
        static int PortalAt(List<double2> pts, double[] arc, double[] floor, Func<double2, double> ground, LaneSpec spec, bool fromEnd, double surveyed)
        {
            int n = pts.Count;
            if (n < 3) return 0;
            double total = arc[n - 1] - arc[0];
            if (total < PortalKeepTube + 3) return 0;
            // Where the mountain begins is asked with the arch's height for a box too: a lid is built in the open, and with its own lower roof 40-50 m at either
            // end of a 130 m one lay open under 8 m of ground (Skjæringen Mariero, Stavanger 2026-12-23).
            double need = RoadConstants.TunnelCrown(spec.Half, new TubeShape(spec.Tube.Half, 0)) * (1 + PortalCoverCrowns), under = RoadConstants.TunnelCrown(spec.Half, spec.Tube) + RoadConstants.TunnelRoofThick(spec.Tube);
            int At(int k) => fromEnd ? n - 1 - k : k;
            double Along(int k) => fromEnd ? arc[n - 1] - arc[At(k)] : arc[At(k)] - arc[0];
            double Over(int k) => ground(pts[At(k)]) - floor[At(k)];
            int byGround = 0;
            if (Over(0) < need)   // else already in the mountain
                for (int k = 1; k < n && byGround == 0 && Along(k) <= PortalShiftMax && total - Along(k) >= PortalKeepTube; k++)
                    if (Over(k) >= need) byGround = k;
            if (surveyed < 0) return byGround;
            int mouth = 0;
            while (mouth + 1 < n && math.abs(Along(mouth + 1) - surveyed) < math.abs(Along(mouth) - surveyed)) mouth++;
            if (mouth > byGround && byGround == 0)
            {
                if (surveyed < PortalInMin || total - Along(mouth) < PortalKeepTube) return 0;
                for (int k = 0; k <= mouth; k++) if (Over(k) >= need) return 0;
                return mouth;
            }
            if (OutToSurvey) while (byGround > mouth && Over(byGround - 1) >= under) byGround--;
            return byGround;
        }

        /// <summary>A portal the ground moved further in than NVDB's comes back out towards it while the ground covers the crown. A/B switch for previews and tests.</summary>
        public static bool OutToSurvey = true;

        /// <summary>How far the ground on both sides must stand over the crossing road's ground for an untagged road to pass over it (m).</summary>
        public const double DryBank = 3;
        /// <summary>The banks are looked for this far along the road from the crossing (m).</summary>
        public const double DryReach = 80;

        /// <summary>
        /// Samples of an untagged road that bridge another road crossing it without a shared node, where the ground says so: within
        /// <see cref="DryReach"/> m along the road either side of the crossing it stands at least <see cref="DryBank"/> m over the other
        /// road's ground (the laser DTM leaves the bridge out: the upper road's embankments, then a gap down to the road under it).
        /// Lillehammer 2026-12-15 (owner: "the two roads crossing ... should get a bridge"): the E6 crosses a local road on an untagged
        /// way, its banks 4–6 m over the road in the DTM (~3 m in the smoother road ground), and was graded through at one height with it. The span runs bank to bank; a crossing
        /// on flat ground (an at-grade crossing mapped without its node) stays on the ground.
        /// </summary>
        internal static bool[] DryCore(RoadWay way, List<double2> pts, double[] along, List<(RoadWay w, int seg)> near, Func<Utm33, float> ground)
        {
            int n = pts.Count;
            if (near == null || near.Count == 0 || n < 2 || Bridges.IsFord(way.Tags)) return null;
            var mine = new HashSet<long>(LongKeys.Comparer);
            foreach (var p in way.Nodes) mine.Add(RoadGraph.NodeKey(p));
            bool[] core = null;
            var seen = new HashSet<(long, int)>();
            foreach (var (o, seg) in near)
            {
                if (o.Id == way.Id || !seen.Add((o.Id, seg))) continue;
                double2 b0 = new double2(o.Nodes[seg].E, o.Nodes[seg].N), db = new double2(o.Nodes[seg + 1].E, o.Nodes[seg + 1].N) - b0;
                for (int i = 0; i + 1 < n; i++)
                {
                    double2 a0 = pts[i], da = pts[i + 1] - a0;
                    double den = da.x * db.y - da.y * db.x;
                    if (math.abs(den) < 1e-9) continue;
                    double2 w = b0 - a0;
                    double t = (w.x * db.y - w.y * db.x) / den, u = (w.x * da.y - w.y * da.x) / den;
                    if (t < 0 || t > 1 || u < 0 || u > 1) continue;
                    double2 at = a0 + da * t;
                    // A junction: the two roads share a node near the crossing (elsewhere they may meet again: not this crossing).
                    bool joins = false;
                    foreach (var p in o.Nodes) if (mine.Contains(RoadGraph.NodeKey(p)) && math.distance(new double2(p.E, p.N), at) < 25) { joins = true; break; }
                    if (joins) continue;
                    double sc = along[i] + t * (along[i + 1] - along[i]);
                    double gb = ground(new Utm33(at.x, at.y)) + DryBank;
                    double half = (ProfileGrader.LaneSpecFor(o.Tags) ?? new LaneSpec(3, 0)).Half + 2;
                    int lo = -1, hi = -1;
                    for (int k = i; k >= 0 && sc - along[k] <= DryReach; k--)
                        if (sc - along[k] >= half && ground(new Utm33(pts[k].x, pts[k].y)) >= gb) { lo = k; break; }
                    for (int k = i + 1; k < n && along[k] - sc <= DryReach; k++)
                        if (along[k] - sc >= half && ground(new Utm33(pts[k].x, pts[k].y)) >= gb) { hi = k; break; }
                    if (lo < 0 || hi < 0) continue;
                    core ??= new bool[n];
                    for (int k = lo; k <= hi; k++) core[k] = true;
                }
            }
            return core;
        }

        /// <summary>How far (m) the roads beyond a large bridge's end are looked at (<see cref="BridgeApproaches"/>), and the steepest their ground may fall or rise from it.</summary>
        internal const double ApproachReach = 160, ApproachGrade = 0.06;

        /// <summary>
        /// The roads up to a large bridge (2026-12-25). Its ends stand at the surveyed height (<see cref="BridgeTable.Crown"/>); the terrain model
        /// has the real embankment beside the water half washed out, metres lower, and the fit pulled the road down to it: 10-40 % right behind
        /// the deck. The ground the fit pulls towards lies within <see cref="ApproachGrade"/> of the deck's end along every road that runs on from
        /// it. Found from the table and the ways alone, so a region that does not hold the bridge does the same with a road it shares.
        /// Returns per way the ends it runs on from: at its start or end, the deck's height, and the metres from the deck to there.
        /// </summary>
        public static Dictionary<long, List<(bool start, double y, double d)>> BridgeApproaches(List<NetPiece> pieces, List<double[]> target, List<double[]> fixedH, Dictionary<long, List<(double y, double d)>> reach = null)
        {
            if (reach == null) { var ways = new Dictionary<long, RoadWay>(LongKeys.Comparer); foreach (var pc in pieces) ways[pc.Way] = pc.Raw; reach = ReachOf(ways.Values); }
            if (reach.Count == 0) return null;
            var found = new Dictionary<long, List<(bool start, double y, double d)>>(LongKeys.Comparer);
            foreach (var pc in pieces)
            {
                if (pc.Tunnel != TunnelKind.None || Bridges.IsBridgeTag(pc.Raw.Tags) || pc.Raw.Nodes.Count < 2 || found.ContainsKey(pc.Way)) continue;
                List<(bool, double, double)> l = null;
                for (int e = 0; e < 2; e++)
                    if (reach.TryGetValue(RoadGraph.NodeKey(pc.Raw.Nodes[e == 0 ? 0 : pc.Raw.Nodes.Count - 1]), out var at)) foreach (var (y, d) in at) (l ??= new List<(bool, double, double)>(2)).Add((e == 0, y, d));
                if (l != null) found[pc.Way] = l;
            }
            for (int pi = 0; pi < pieces.Count; pi++)
                if (found.TryGetValue(pieces[pi].Way, out var l))
                    for (int i = 0; i < target[pi].Length; i++)
                        if (double.IsNaN(fixedH[pi][i])) target[pi][i] = Approach(target[pi][i], pieces[pi].S[i], pieces[pi].RawLength, l);
                        else if (pieces[pi].Bridge != null && pieces[pi].Bridge[i]) fixedH[pi][i] = Approach(fixedH[pi][i], pieces[pi].S[i], pieces[pi].RawLength, l);   // a causeway the terrain model has under water, spanned like a bridge (Lepsøybrua: the road began 16 m under the deck's end)
            return found;
        }

        /// <summary>
        /// The nodes within <see cref="ApproachReach"/> of a large bridge's end along the roads and the ordinary decks that run on from it (a slip road's
        /// deck beside Puddefjordsbroen fell 19 % to the terrain model's ground), each with that end's height and the metres to it.
        /// </summary>
        public static Dictionary<long, List<(double y, double d)>> ReachOf(IEnumerable<RoadWay> ways)
        {
            var reach = new Dictionary<long, List<(double y, double d)>>(LongKeys.Comparer); var from = new Dictionary<long, double>(LongKeys.Comparer);
            var ends = new Dictionary<long, List<(long to, double len)>>(LongKeys.Comparer);
            foreach (var w in ways)
            {
                if (w?.Nodes == null || w.Nodes.Count < 2 || Tunnels.KindOf(w.Tags) != TunnelKind.None) continue;
                Utm33 a = w.Nodes[0], b = w.Nodes[w.Nodes.Count - 1]; long ka = RoadGraph.NodeKey(a), kb = RoadGraph.NodeKey(b); double len = 0;
                for (int i = 1; i < w.Nodes.Count; i++) len += math.distance(new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i - 1].E, w.Nodes[i - 1].N));
                foreach (var (k, p, to) in new[] { (ka, a, kb), (kb, b, ka) })
                {
                    double y = BridgeTable.EndY(new double2(p.E, p.N));
                    if (double.IsNaN(y) && Bridges.IsBridgeTag(w.Tags)) { var o = k == ka ? b : a; if (!double.IsNaN(BridgeTable.InsideY(new double2(o.E, o.N), 1.5f))) y = BridgeTable.EndBeside(new double2(p.E, p.N)); }   // a fork of the deck
                    if (!double.IsNaN(y)) from[k] = y;
                    if (len >= ApproachReach) continue;
                    if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<(long, double)>(2);
                    l.Add((to, len));
                }
            }
            foreach (var kv in from)
            {
                var best = new Dictionary<long, double>(LongKeys.Comparer) { [kv.Key] = 0 }; var next = new Queue<long>(); next.Enqueue(kv.Key);
                while (next.Count > 0)
                {
                    long k = next.Dequeue(); double d = best[k];
                    if (ends.TryGetValue(k, out var l)) foreach (var (to, len) in l) if (d + len < ApproachReach && (!best.TryGetValue(to, out double was) || d + len < was - 1e-6)) { best[to] = d + len; next.Enqueue(to); }
                }
                foreach (var b in best) { if (!reach.TryGetValue(b.Key, out var l)) reach[b.Key] = l = new List<(double, double)>(1); l.Add((kv.Value, b.Value)); }
            }
            return reach;
        }

        /// <summary>The ground <paramref name="g"/> at a way's station <paramref name="s"/>, kept within <see cref="ApproachGrade"/> of the large bridges' ends the way runs on from.</summary>
        static double Approach(double g, double s, double len, List<(bool start, double y, double d)> from)
        {
            if (from != null) foreach (var (start, y, d0) in from) { double d = d0 + (start ? s : len - s); if (d < ApproachReach) g = math.clamp(g, y - ApproachGrade * d, y + ApproachGrade * d); }
            return g;
        }

        /// <summary>A tagged bridge's deck over its whole raw line: the existing deck grading (bank to bank, smoothed, arch, clearance).</summary>
        static (double[] st, double[] h) DeckProfile(List<double2> raw, Func<Utm33, float> ground, Func<double2, bool> wet, List<(double s, double ground, double reach)> under,
            double y0 = double.NaN, double y1 = double.NaN, bool asBefore = false)
        {
            var (pts, st) = RawResample(raw);
            int n = pts.Count;
            var g = new double[n]; var wetAt = new bool[n];
            for (int i = 0; i < n; i++) { g[i] = math.max(RoadGraph.MinGradeGround, ground(new Utm33(pts[i].x, pts[i].y))); wetAt[i] = wet != null && wet(pts[i]); }
            double[] AlongTheGround()
            {
                var u = new double[n]; for (int i = 0; i < n; i++) u[i] = double.IsNaN(g[i]) || double.IsInfinity(g[i]) ? RoadGraph.MinGradeGround : g[i];
                return ProfileGrader.SmoothRoadHeights(u, ProfileGrader.SampleStep, pinEnds: true);
            }
            if (double.IsNaN(y0) && double.IsNaN(y1) && (under == null || under.Count == 0) && Bridges.OverLand(st, g, wetAt) && BridgeTable.Of(pts) == null)
            {
                RallyLog.Info(FormattableString.Invariant($"roads: a way of {st[n - 1]:0} m at {pts[0].x:0}, {pts[0].y:0} is tagged as a bridge but the land stands over it: laid along the ground"));
                return (st, AlongTheGround());
            }
            // An end that runs into a tunnel mouth (StructureJoins): the joint's height, which the portal takes too, not the ground at the end node.
            if (!double.IsNaN(y0)) g[0] = y0;
            if (!double.IsNaN(y1)) g[n - 1] = y1;
            var spans = new List<BridgeSpan> { new BridgeSpan(0, n - 1) };
            var raised = (double[])g.Clone();
            Bridges.BridgeRaw(raised, st, spans);
            var h = ProfileGrader.SmoothRoadHeights(raised, ProfileGrader.SampleStep, pinEnds: true);
            // Within JoinReach of a joined end the DTM is the cliff the tunnel enters, smeared out over the water (Hardangerbrua: 58 m at
            // the Bu end, 24 m 40 m out): the deck keeps its clearance only over ground under the joint's height there.
            double2 e0 = pts[0], e1 = pts[n - 1];
            float Under(double2 p)
            {
                float gg = ground(new Utm33(p.x, p.y));
                if (!double.IsNaN(y0) && math.distance(p, e0) < JoinReach) gg = math.min(gg, (float)(y0 - Bridges.DryClearance));
                if (!double.IsNaN(y1) && math.distance(p, e1) < JoinReach) gg = math.min(gg, (float)(y1 - Bridges.DryClearance));
                return gg;
            }
            Bridges.ApplyProfile(pts, st, h, spans, wetAt, Under);
            BridgeTable.Crown(pts, st, h, !double.IsNaN(y0), !double.IsNaN(y1));   // a large bridge: the road's surveyed vertical curve (2026-12-24)
            double[] graded = under != null && under.Count > 0 && !(double.IsNaN(y0) && double.IsNaN(y1)) && BridgeTable.Of(pts) == null ? (double[])h.Clone() : null;   // (a large bridge's ends are the survey's: a lift there is small and its road takes it)
            Bridges.KeepHeadroom(st, h, under, asBefore);   // over the roads passing under it (2026-12-09)
            if (graded != null && !asBefore) Bridges.EaseToPins(st, h, graded, under, y0, y1);
            if (Bridges.Impossible(st, h, out double off))   // never drawn or driven, only logged: the road along the ground instead
            {
                RallyLog.Info(FormattableString.Invariant($"roads: a deck of {st[n - 1]:0} m at {pts[0].x:0}, {pts[0].y:0} would stand {off:0} m off the line between its ends: laid along the ground"));
                h = AlongTheGround();
            }
            return (st, h);
        }

        /// <summary>A/B switch: false leaves a road under a bridge where the first fit put it.</summary>
        public static bool DigUnder = true;
        /// <summary>Under the bridge as firm as the crowns; the ramps on both sides (<see cref="DigRun"/> m per metre down) only lean on their line.</summary>
        const double DigWeight = TieWeight, RampWeight = 100, DigRun = 50;
        /// <summary>The room (m) under a bridge that is worth a steep dip.</summary>
        const double MustRoom = 3.05;
        /// <summary>Road samples pulled down under a bridge by the second fit.</summary>
        public int Dug;

        /// <summary>
        /// What the second fit pulls down (variable, height, weight): the samples of a road under a road bridge that leaves less than <see cref="RoadConstants.OverpassClearance"/> and the slab, all by the same drop, on their own slope,
        /// and from there out along every road that goes on, across way ends and junctions, a ramp of <see cref="DigRun"/> m per metre. A height that is fixed (a region's border, a bridge, a tunnel's mouth) stays: for the law's 4.7 m the drop
        /// is no more than a road climbs back to it at 2 % on average (3 % at most), for the <see cref="MustRoom"/> a car and a van need at 10 %.
        /// </summary>
        static List<(int v, double y, double w)> DigTargets(RoadNetwork net, List<int[]> vars, List<double[]> along, double[] x, DeckShadows shadows, NetworkFit fit)
        {
            var list = new List<(int, double, double)>(); var decks = new Dictionary<long, List<int>>(LongKeys.Comparer); var digs = new List<(List<int> under, double dig, double must)>();
            bool Deck(NetPiece p) => p.Tunnel == TunnelKind.None && Bridges.IsBridgeTag(p.Raw.Tags);
            for (int pi = 0; pi < net.Pieces.Count; pi++)
                if (Deck(net.Pieces[pi])) { if (!decks.TryGetValue(net.Pieces[pi].Way, out var l)) decks[net.Pieces[pi].Way] = l = new List<int>(1); l.Add(pi); }
            if (decks.Count == 0) return list;
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var pc = net.Pieces[pi]; if (pc.Tunnel != TunnelKind.None || Deck(pc)) continue;
                foreach (var (us, u, deck, on, dv) in shadows.Crossed(pc.Raw))
                {
                    if (!decks.TryGetValue(deck.Id, out var dl)) continue;
                    double at = Station(pc.Raw, us, u), od = Station(deck, on, dv), half = RoadConstants.DeckHalf((ProfileGrader.LaneSpecFor(deck.Tags) ?? new LaneSpec(3, 0)).Half) + 3;
                    foreach (int di in dl)
                    {
                        var d = net.Pieces[di]; int m = d.Points.Count; if (od < d.S[0] - 0.5 || od > d.S[m - 1] + 0.5) continue;
                        int k = 0; while (k + 2 < m && d.S[k + 1] < od) k++;
                        // Room as the law asks, a little more for the camber; a road that has it stays where it is.
                        double top = math.lerp(x[vars[di][k]], x[vars[di][k + 1]], math.saturate((od - d.S[k]) / math.max(1e-3, d.S[k + 1] - d.S[k]))), need = top - RoadConstants.OverpassClearance - RoadConstants.DeckThickness + 0.15, dig = 0;
                        double2 a = new double2(deck.Nodes[on].E, deck.Nodes[on].N), t = math.normalizesafe(new double2(deck.Nodes[on + 1].E, deck.Nodes[on + 1].N) - a); var under = new List<int>();
                        for (int i = 0; i < pc.Points.Count; i++)
                        {
                            if (math.abs(pc.S[i] - at) > 40) continue; var q = pc.Points[i] - a; if (math.abs(q.x * t.y - q.y * t.x) > half) continue;   // under its width
                            under.Add(vars[pi][i]); dig = math.max(dig, x[vars[pi][i]] - need);
                        }
                        if (dig >= 0.05) digs.Add((under, math.min(dig, DigMost), math.clamp(dig - (RoadLaws.Room - MustRoom), 0, DigMost)));
                    }
                }
            }
            if (digs.Count == 0) return list;
            var roads = new Joined(net, vars, along, x.Length); var held = roads.Held;
            var drop = new Dictionary<int, (double d, bool under)>(); var queue = new SortedSet<(double d, int v)>();
            foreach (var (under, most, must) in digs)
            {
                double run = math.max(30, most * DigRun), room = double.MaxValue; var dist = new Dictionary<int, double>(); queue.Clear();
                foreach (int v in under) { dist[v] = 0; queue.Add((0, v)); }
                while (queue.Count > 0)
                {
                    var (d, v) = queue.Min; queue.Remove(queue.Min); if (fit.IsFixed(v) || held.Contains(v)) { room = math.min(room, d); continue; }
                    for (int e = roads.Head[v]; e >= 0; e = roads.Next[e]) { int u = roads.To[e]; double n = d + roads.Len[e]; if (n >= run || dist.TryGetValue(u, out double o) && o <= n) continue; if (dist.ContainsKey(u)) queue.Remove((dist[u], u)); dist[u] = n; queue.Add((n, u)); }
                }
                double dig = math.max(math.min(most, room * 0.02), math.min(must, room * 0.1)); if (dig < 0.05) continue; run = math.min(room, math.max(30, dig * DigRun));
                foreach (var kv in dist)
                {
                    if (kv.Value >= run || fit.IsFixed(kv.Key)) continue; double d = kv.Value <= 0 ? dig : dig * Bridges.Smoothstep(1 - kv.Value / run);
                    if (!drop.TryGetValue(kv.Key, out var had) || d > had.d) drop[kv.Key] = (d, kv.Value <= 0 || had.under && d <= had.d);
                }
            }
            foreach (var kv in drop) list.Add((kv.Key, x[kv.Key] - kv.Value.d, kv.Value.under ? DigWeight : RampWeight));
            list.Sort((p, q) => p.Item1.CompareTo(q.Item1)); return list;
        }

        /// <summary>The roads as they hang together: every variable's neighbours along the pieces (no tubes, no decks; what those hold is <see cref="Held"/>).</summary>
        sealed class Joined
        {
            public readonly int[] Head; public readonly List<int> Next = new List<int>(), To = new List<int>(); public readonly List<double> Len = new List<double>(); public readonly HashSet<int> Held = new HashSet<int>();
            public Joined(RoadNetwork net, List<int[]> vars, List<double[]> along, int count)
            {
                Head = new int[count]; Array.Fill(Head, -1); void Link(int a, int b, double l) { To.Add(b); Len.Add(l); Next.Add(Head[a]); Head[a] = To.Count - 1; }
                for (int pi = 0; pi < net.Pieces.Count; pi++)
                {
                    var v = vars[pi]; var p = net.Pieces[pi]; bool own = p.Tunnel != TunnelKind.None || Bridges.IsBridgeTag(p.Raw.Tags);
                    for (int i = 0; i < v.Length; i++) { if (own) { Held.Add(v[i]); continue; } if (i > 0 && v[i] != v[i - 1]) { double l = along[pi][i] - along[pi][i - 1]; Link(v[i], v[i - 1], l); Link(v[i - 1], v[i], l); } }
                }
            }
        }

        /// <summary>Metres from a way's first node to a point on one of its segments.</summary>
        static double Station(RoadWay w, int seg, double part)
        {
            double s = 0; for (int i = 0; i <= seg; i++) { double l = math.distance(new double2(w.Nodes[i].E, w.Nodes[i].N), new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N)); s += i < seg ? l : l * part; }
            return s;
        }

        /// <summary>A/B switch: a road under a bridge is held at the height the bridge measured its headroom from, this much more than by its ground.</summary>
        public static bool HoldUnder = false;
        const double HoldWeight = 200, DigMost = 3;

        /// <summary>The road body's mound of a way (Core/RoadBody.Mound, from its tags only: the same in every region and load order).</summary>
        public static float MoundOf(RoadWay way) => way?.Tags == null ? 0f : RoadBody.Mound(way.Kind, way.Maxspeed, way.Tag("service"), way.Surface);

        /// <summary>The height where a way crosses a region border: the way alone fitted over ±PinWindow of its raw line, sampled every
        /// 5 m from the crossing (the same samples, ground and weights whichever region asks).</summary>
        static double BorderPin(RoadWay way, double sX, byte cls, Func<Utm33, float> ground, List<(bool start, double y, double d)> approach = null, DeckShadows shadows = null, bool border = true)
        {
            var raw = new List<double2>(way.Nodes.Count);
            foreach (var p in way.Nodes) raw.Add(new double2(p.E, p.N));
            var rawSt = new double[raw.Count];
            for (int i = 1; i < raw.Count; i++) rawSt[i] = rawSt[i - 1] + math.distance(raw[i], raw[i - 1]);
            double len = rawSt[raw.Count - 1], step = ProfileGrader.SampleStep;
            // A crossing a hair past the way's end (the map data bundle's 0.4 m coordinates, 2026-12-08) left no sample and
            // threw (ArgumentOutOfRangeException at g[zero]): the crossing is kept on the way.
            sX = math.clamp(sX, 0, len);
            int kLo = -(int)math.floor(math.min(PinWindow, sX) / step), kHi = (int)math.floor(math.min(PinWindow, len - sX) / step);
            float mound = MoundOf(way);   // as the region fit's target
            var g = new List<double>(); var at = new List<double>();
            int seg = 0, zero = -kLo;
            for (int k = kLo; k <= kHi; k++)
            {
                double s = sX + k * step;
                while (seg + 2 < raw.Count && rawSt[seg + 1] < s) seg++;
                while (seg > 0 && rawSt[seg] > s) seg--;
                double t = math.saturate((s - rawSt[seg]) / math.max(1e-9, rawSt[seg + 1] - rawSt[seg]));
                var p = math.lerp(raw[seg], raw[seg + 1], t);
                double own = math.max(RoadGraph.MinGradeGround, ground(new Utm33(p.x, p.y))); if (shadows != null) own = shadows.At(way, s, own, border ? sX : double.NaN);
                g.Add(Approach(MouthHeights.At(way.Id, s, own + (shadows != null ? mound * shadows.Body(way, s, border ? sX : double.NaN) : mound)), s, len, approach)); at.Add(k * step);
            }
            if (g.Count < 3) return g[zero];
            return NetworkFit.FitLine(g, at, Lambda(cls), GroundWeight)[zero];
        }

        // ---- Segments of the region's pieces (48 m cells by their middle) for the ties and the covered flags. ----------------

        sealed class SegIndex
        {
            public const double Cell = 48;
            public readonly List<NetPiece> Pieces;
            public readonly Dictionary<long, List<(int piece, int k)>> Buckets = new Dictionary<long, List<(int, int)>>(LongKeys.Comparer);
            public float MaxFlat = RoadConstants.FlatHalf(5.25f);
            public SegIndex(List<NetPiece> pieces) { Pieces = pieces; }
            public void AddPiece(int pi)
            {
                var pc = Pieces[pi];
                MaxFlat = math.max(MaxFlat, RoadConstants.FlatHalf(pc.Spec.Half));
                for (int k = 0; k + 1 < pc.Points.Count; k++)
                {
                    long b = Key((pc.Points[k] + pc.Points[k + 1]) * 0.5);
                    if (!Buckets.TryGetValue(b, out var l)) Buckets[b] = l = new List<(int, int)>(8);
                    l.Add((pi, k));
                }
            }
            public static long Key(double2 p) => ((long)math.floor(p.x / Cell) << 32) ^ (uint)(long)math.floor(p.y / Cell);
            /// <summary>Every segment whose middle is within reach + half a segment of p, into <paramref name="output"/> (cleared).</summary>
            public void Near(double2 p, double reach, List<(int piece, int k)> output)
            {
                output.Clear();
                double r = reach + ProfileGrader.SampleStep;
                int bx0 = (int)math.floor((p.x - r) / Cell), bx1 = (int)math.floor((p.x + r) / Cell);
                int bz0 = (int)math.floor((p.y - r) / Cell), bz1 = (int)math.floor((p.y + r) / Cell);
                for (int bz = bz0; bz <= bz1; bz++)
                    for (int bx = bx0; bx <= bx1; bx++)
                        if (Buckets.TryGetValue(((long)bx << 32) ^ (uint)bz, out var l)) output.AddRange(l);
            }
        }

        static bool Layered(NetPiece pc, int k) => pc.Tunnel == TunnelKind.Tube || pc.Bridge[k] && pc.Bridge[k + 1];

        /// <summary>
        /// Junction plateaus: a sample on another road's flat band is tied to that
        /// road's height there, when the two share a node within <see cref="TieAlong"/> along both, or the sample is that close to
        /// its own way's end (a side road ending on a road without a shared node). Ground roads only (decks and tubes meet roads at
        /// shared nodes, which are one variable).
        /// </summary>
        static IEnumerator TieCandidates(RoadNetwork net, SegIndex index, List<int[]> vars, List<double[]> along, List<double[]> fixedH, List<(int s, int a, int b, double t)> output, List<(int piece, int by, int s, int a, int b, double t, double w)> beside, Func<bool> over)
        {
            var near = new List<(int piece, int k)>(256); var sides = new List<(int q, int k, double t, double o)>();
            var shared = new List<Dictionary<int, double>>(net.Pieces.Count);
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var d = new Dictionary<int, double>();
                var pc = net.Pieces[pi];
                foreach (var (node, smp) in pc.Nodes)
                    if (net.NodeCount.TryGetValue(node, out var c) && c > 1 && !d.ContainsKey(vars[pi][smp])) d[vars[pi][smp]] = along[pi][smp];
                shared.Add(d);
                if ((pi & 63) == 63 && over()) yield return null;
            }
            double reach = index.MaxFlat;
            for (int pi = 0; pi < net.Pieces.Count; pi++)
            {
                var pc = net.Pieces[pi]; var arc = along[pi]; int n = pc.Points.Count;
                if (pc.Tunnel == TunnelKind.Tube) continue;
                for (int i = 0; i < n; i++)
                {
                    if (pc.Bridge[i] || !double.IsNaN(fixedH[pi][i])) continue;
                    var p = pc.Points[i];
                    int bestQ = -1, bestK = 0; double bestScore = double.PositiveInfinity, bestT = 0;
                    index.Near(p, reach + pc.Spec.Half, near); sides.Clear(); var dir = math.normalizesafe(pc.Points[math.min(n - 1, i + 1)] - pc.Points[math.max(0, i - 1)]);
                    foreach (var (qi, k) in near)
                    {
                        var q = net.Pieces[qi];
                        if (Abreast(pc, p, dir, q, k, out double at, out double overlap) && Fork(vars[pi], along[pi], i, vars[qi], k)) { int o = sides.FindIndex(x => x.q == qi); if (o < 0) sides.Add((qi, k, at, overlap)); else if (overlap > sides[o].o) sides[o] = (qi, k, at, overlap); }
                        // Only onto a road that outranks this one (as the old conform): ties both ways between two roads side by side
                        // projected onto each other at offset places and held both flat (a pair of roads 10 m off the ground).
                        if (q.Way == pc.Way || Layered(q, k) || !Outranks(q, pc)) continue;
                        double2 a = q.Points[k], ab = q.Points[k + 1] - a;
                        double l2 = math.lengthsq(ab); if (l2 < 1e-12) continue;
                        double tRaw = math.dot(p - a, ab) / l2;
                        // Not past the other road's square end (a way going on from where it ends is not on it).
                        if (tRaw < 0 && k == 0 && q.StartsWayEnd || tRaw > 1 && k + 2 == q.Points.Count && q.EndsWayEnd) continue;
                        double t = math.saturate(tRaw), dist = math.distance(p, a + ab * t);
                        double flat = RoadConstants.FlatHalf(q.Spec.Half);
                        // Only on its flat band: tied 6 m beyond it, short connectors ending on a road were pulled onto it whole (an 8 m
                        // stub and a one-way pair at Drammen x_four sat 0.9 m under the ground and the terrain showed over them).
                        if (dist > flat) continue;
                        double score = dist - flat;
                        if (score < bestScore) { bestScore = score; bestQ = qi; bestK = k; bestT = t; }
                    }
                    if (sides.Count > 1) sides.Sort((x, y) => Leads(net.Pieces[x.q], net.Pieces[y.q]) ? -1 : Leads(net.Pieces[y.q], net.Pieces[x.q]) ? 1 : x.q.CompareTo(y.q));   // the leading one first
                    foreach (var (sq, sk, st, so) in sides) if (vars[pi][i] != vars[sq][sk] && vars[pi][i] != vars[sq][sk + 1]) beside.Add((pi, sq, vars[pi][i], vars[sq][sk], vars[sq][sk + 1], st, math.saturate(so)));
                    if (bestQ < 0) continue;
                    var qv = vars[bestQ]; int va = qv[bestK], vb = qv[bestK + 1], vs = vars[pi][i];
                    if (vs == va || vs == vb) continue;
                    double qArc = along[bestQ][bestK] + bestT * (along[bestQ][bestK + 1] - along[bestQ][bestK]);
                    bool close = pc.StartsWayEnd && arc[i] <= TieAlong || pc.EndsWayEnd && arc[n - 1] - arc[i] <= TieAlong;
                    if (!close)
                        foreach (var kv in shared[pi])
                            if (math.abs(kv.Value - arc[i]) <= TieAlong && shared[bestQ].TryGetValue(kv.Key, out var qa) && math.abs(qa - qArc) <= TieAlong) { close = true; break; }
                    if (close) output.Add((vs, va, vb, bestT));
                    if ((i & 31) == 31 && over()) yield return null;
                }
                if (over()) yield return null;
            }
        }

        /// <summary>A ribbon stands in for another way's only this close to that way's height (the car would feel a step).</summary>
        const double CoverStep = 0.3;
        /// <summary>A point this close to the square end of another way's ribbon (along it) is not under that ribbon.</summary>
        const double EndMargin = 0.5;

        /// <summary>A/B switch: false leaves roads whose carriageways overlap side by side at the heights of their own ground.</summary>
        public static bool TieAbreast = true;
        /// <summary>Two roads side by side further apart in height than this (m) are on two levels (a terrace, a ramp to a garage).</summary>
        const double AbreastMost = 2.4;
        /// <summary>How fast that change fades along the road beyond (m per metre).</summary>
        const double AbreastRamp = 0.02;
        /// <summary>Rounds of <see cref="Settle"/>, and the leading road's part of the way to each other.</summary>
        const int SettleRounds = 60; const double LeadPart = 0.25;

        /// <summary>
        /// The heights of roads that lie beside each other, and of paired carriageways, settled among all of them: again and again every two that differ move towards each other, the leading road by <see cref="LeadPart"/> of the way, a
        /// bridge or another fixed height not at all. The result lies between the heights they had. (Taken one after the other, each following the one that leads it, a road was left behind when its leader followed a third, and
        /// some were carried 8 m away.) Returns the variables of roads that overlap; two further apart than <see cref="AbreastMost"/> are left as they are.
        /// </summary>
        static HashSet<int> Settle(double[] x, double[] first, List<(int piece, int by, int s, int a, int b, double t, double w)> beside, List<(int s, int a, int b, double t, double allow)> pairs, NetworkFit fit)
        {
            var met = new HashSet<int>(); var near = new List<(int s, int a, int b, double t, double allow, double part)>();
            foreach (var (_, _, s, a, b, t, w) in beside)
            {
                if (math.abs(first[s] - math.lerp(first[a], first[b], t)) >= AbreastMost || fit.IsFixed(s) && fit.IsFixed(a) && fit.IsFixed(b)) continue;
                near.Add((s, a, b, t, 0, 1 - LeadPart)); met.Add(s); met.Add(a); met.Add(b);
            }
            if (near.Count == 0) return met;
            foreach (var (s, a, b, t, allow) in pairs) near.Add((s, a, b, t, allow, 0.5));
            for (int round = 0; round < SettleRounds; round++)
            {
                double most = 0;
                foreach (var (s, a, b, t, allow, part) in near)
                {
                    double other = math.lerp(x[a], x[b], t), off = x[s] - (allow > 0 ? PairTarget(x[s], other, allow) : other); if (math.abs(off) < 1e-3) continue;
                    bool fs = fit.IsFixed(s), fa = fit.IsFixed(a), fb = fit.IsFixed(b); if (fs && fa && fb) continue; most = math.max(most, math.abs(off));
                    double mine = fs ? 0 : fa && fb ? 1 : part, theirs = 1 - mine, norm = (1 - t) * (1 - t) + t * t; x[s] -= off * mine;
                    if (!fa) x[a] += off * theirs * (1 - t) / norm; if (!fb) x[b] += off * theirs * t / norm;
                }
                if (most < 0.01) break;
            }
            return met;
        }

        /// <summary>
        /// A road gives way to the one beside it only as far as it stays within the laws of slope and of sudden change (<see cref="RoadLaws"/>) that it kept before: where the way to the common height is too short for it (a slip road
        /// that has just climbed, a street between two junctions) it goes a part of the way, and a part of the step stays.
        /// </summary>
        static void KeepLaws(RoadNetwork net, List<int[]> vars, double[] before, double[] x, List<int> moved, List<(int s, int a, int b, double t, double allow)> pairs)
        {
            var part = new Dictionary<int, double>(); foreach (int v in moved) part[v] = 1; if (part.Count == 0) return;
            // The roads as the laws see them, over their joints: with each sample's variable for its height.
            for (int pi = 0; pi < net.Pieces.Count; pi++) { var h = net.Pieces[pi].Heights = new double[vars[pi].Length]; for (int i = 0; i < h.Length; i++) h[i] = vars[pi][i]; }
            var lines = RoadLaws.Lines(net.Pieces); foreach (var p in net.Pieces) p.Heights = null;
            lines.RemoveAll(l => !l.H.Exists(h => part.ContainsKey((int)h))); const double step = 5, near = 0.75;
            var twin = new Dictionary<int, (int a, int b, double t)>(); foreach (var (c, a, b, t, _) in pairs) twin[c] = (a, b, t);
            for (int round = 0; round < 12; round++)
            {
                var less = new HashSet<int>();
                foreach (var l in lines)
                {
                    double end = l.S[l.S.Count - 1], len = math.min(RoadLaws.Window, end), maxS = near * RoadLaws.MaxSlope(l.Rank), maxB = near * RoadLaws.MaxBreak(l.Rank); if (len < 4) continue;
                    double At(double[] of, double s) { int i = l.S.BinarySearch(s); if (i < 0) i = ~i; if (i == 0) return of[(int)l.H[0]]; if (i >= l.S.Count) return of[(int)l.H[l.S.Count - 1]]; return math.lerp(of[(int)l.H[i - 1]], of[(int)l.H[i]], (s - l.S[i - 1]) / math.max(1e-9, l.S[i] - l.S[i - 1])); }
                    void Less(double s0, double s1) { for (int i = 0; i < l.S.Count; i++) if (l.S[i] >= s0 - len / 2 && l.S[i] <= s1 + len / 2 && part.TryGetValue((int)l.H[i], out double p) && p > 0) less.Add((int)l.H[i]); }
                    for (double s = 0; s + len <= end + 1e-6; s += step)
                    {
                        double a = At(x, s), b = At(x, s + len), a0 = At(before, s), b0 = At(before, s + len), g = (b - a) / len, g0 = (b0 - a0) / len; if (math.abs(g) > maxS && math.abs(g) > math.abs(g0) + 1e-3) Less(s, s + len);
                        if (s + 2 * len > end + 1e-6) continue;
                        double t = (At(x, s + 2 * len) - b) / len - g, t0 = (At(before, s + 2 * len) - b0) / len - g0; if (math.abs(t) > maxB && math.abs(t) > math.abs(t0) + 1e-3) Less(s, s + 2 * len);
                    }
                    // Paired carriageways: as steep as each other.
                    for (int i = 0, j = 0; i < l.S.Count; i++)
                    {
                        if (!twin.TryGetValue((int)l.H[i], out var p)) continue; while (j < l.S.Count && l.S[j] < l.S[i] + len - 1) j++; if (j == l.S.Count) break; if (l.S[j] > l.S[i] + 2 * len || !twin.TryGetValue((int)l.H[j], out var q)) continue;
                        double Apart(double[] of) => (of[(int)l.H[j]] - math.lerp(of[q.a], of[q.b], q.t) - of[(int)l.H[i]] + math.lerp(of[p.a], of[p.b], p.t)) / (l.S[j] - l.S[i]);
                        double d = math.abs(Apart(x)); if (d <= near * RoadLaws.TwinSlope || d <= math.abs(Apart(before)) + 1e-3) continue; Less(l.S[i], l.S[j]); foreach (int v in new[] { p.a, p.b, q.a, q.b }) if (part.TryGetValue(v, out double pv) && pv > 0) less.Add(v);
                    }
                }
                if (less.Count == 0) break; foreach (int v in less) { double p = part[v] * 0.7; part[v] = p < 0.1 ? 0 : p; x[v] = before[v] + (x[v] - before[v]) * (p < 0.1 ? 0 : 0.7); }
            }
        }

        /// <summary>Samples tied to the road beside them.</summary>
        public int Abreasts;
        /// <summary>
        /// Which of two roads side by side keeps its height: a bridge, which cannot move, else the one that outranks the other. A slip road comes after a road of its class: <see cref="Outranks"/> takes the longer one, and at Ring 3
        /// (59.95330, 10.76316) the main road's bridge went down 2 m to a slip road's that is 0.3 m longer.
        /// </summary>
        public static bool Leads(NetPiece a, NetPiece b)
        {
            bool da = Bridges.IsBridgeTag(a.Raw.Tags), db = Bridges.IsBridgeTag(b.Raw.Tags); if (da != db) return da;
            if (a.Class == b.Class) { bool la = RoadLaws.RankOf(a.Raw.Tags) == RoadLaws.Rank.Ramp, lb = RoadLaws.RankOf(b.Raw.Tags) == RoadLaws.Rank.Ramp; if (la != lb) return lb; }
            return Outranks(a, b);
        }
        /// <summary>
        /// Only near a node the two share, where one leaves the other: until their carriageways are clear of each other they are one surface. (All roads side by side: too many slip roads over a tube or a deck were pulled off their level,
        /// crossings under 3 m 5 -> 10 on 54 regions, 2026-12-28.)
        /// </summary>
        const double ForkRun = 45;
        static bool Fork(int[] mine, double[] along, int i, int[] its, int k)
        {
            for (int step = -1; step <= 1; step += 2)
                for (int j = i; j >= 0 && j < mine.Length && math.abs(along[j] - along[i]) <= ForkRun; j += step)
                    for (int m = math.max(0, k - 12); m <= math.min(its.Length - 1, k + 12); m++) if (its[m] == mine[j]) return true;
            return false;
        }

        /// <summary>Two roads side by side count from this cosine between them (45°) and this overlap of their carriageways (m) on.</summary>
        const double AbreastCos = 0.71, AbreastOverlap = 0.2;
        /// <summary>Whether a point of a road, heading <paramref name="dir"/>, lies beside segment <paramref name="k"/> of a road that outranks it so that their carriageways overlap; where along it, and by how much (m).</summary>
        internal static bool Abreast(NetPiece p, double2 at, double2 dir, NetPiece q, int k, out double t, out double overlap)
        {
            t = 0; overlap = double.NegativeInfinity; if (q.Way == p.Way || q.Tunnel != TunnelKind.None || !Leads(q, p)) return false;
            double2 a = q.Points[k], ab = q.Points[k + 1] - a; double l2 = math.lengthsq(ab); if (l2 < 1e-9 || math.abs(math.dot(ab, dir)) < AbreastCos * math.sqrt(l2)) return false;
            t = math.dot(at - a, ab) / l2; if (t < 0 && k == 0 || t > 1 && k + 2 == q.Points.Count) return false;   // past its end
            // Where the one goes on as the other (a way end each, near by, the roads leaving it opposite ways) they lie one behind the other.
            double2 Away(NetPiece r)
            {
                int n = r.Points.Count - 1; bool first = math.distancesq(at, r.Points[0]) <= math.distancesq(at, r.Points[n]); return math.distancesq(at, r.Points[first ? 0 : n]) < 64 ? first ? r.Points[1] - r.Points[0] : r.Points[n - 1] - r.Points[n] : double2.zero;
            }
            if (math.dot(Away(p), Away(q)) < 0) return false;
            t = math.saturate(t); overlap = p.Spec.Half + q.Spec.Half - math.distance(at, a + ab * t); return overlap > AbreastOverlap;
        }

        static bool Outranks(NetPiece a, NetPiece b) => a.Class != b.Class ? a.Class < b.Class : a.RawLength != b.RawLength ? a.RawLength > b.RawLength : a.Way < b.Way;

        /// <summary>
        /// <see cref="NetPiece.Covered"/> (the rule RoadGraph's grading used, on the region's own pieces): a sample on the flat band of
        /// another road that outranks it, at its height, is drawn by that road (the fallback mouths read it).
        /// </summary>
        static IEnumerator Cover(NetPiece pc, SegIndex index, List<(int piece, int k)> near, List<(int piece, int k)> near2, Func<bool> over)
        {
            int n = pc.Points.Count;
            bool tube = pc.Tunnel == TunnelKind.Tube;
            for (int i = 0; i < n; i++)
            {
                if (tube && i > 0 && i < n - 1 || pc.Bridge[i]) continue;
                var p = pc.Points[i];
                NetPiece best = null; int bestK = 0; double bestScore = double.PositiveInfinity, bestD = 0, bestT = 0;
                index.Near(p, index.MaxFlat + RoadConstants.CarveApron + RoadGraph.JunctionFlat, near);
                foreach (var (qi, k) in near)
                {
                    var q = index.Pieces[qi];
                    if (q.Way == pc.Way) continue;
                    double2 a = q.Points[k], ab = q.Points[k + 1] - a;
                    double l2 = math.lengthsq(ab); if (l2 == 0) l2 = 1;
                    double t = math.clamp(math.dot(p - a, ab) / l2, 0, 1), d = math.distance(p, a + ab * t);
                    if (d > 30) continue;
                    double score = d - RoadConstants.FlatHalf(q.Spec.Half);
                    if (score < bestScore) { bestScore = score; best = q; bestK = k; bestD = d; bestT = t; }
                }
                if (best == null) continue;
                bool qBridge = best.Bridge[bestK] && best.Bridge[bestK + 1], qTunnel = best.Tunnel == TunnelKind.Tube;
                double qy = math.lerp(best.Heights[bestK], best.Heights[bestK + 1], bestT);
                if ((qBridge || qTunnel) && math.abs(qy - pc.Heights[i]) > RoadGraph.PassOver || (!tube && qTunnel)) continue;
                if (bestD > RoadConstants.FlatHalf(best.Spec.Half) + RoadConstants.CarveApron + RoadGraph.JunctionFlat) continue;
                pc.Covered[i] = bestD <= RoadConstants.FlatHalf(best.Spec.Half) && !qBridge && !qTunnel && UnderAnother(p, pc, pc.Heights[i], index, near2);
                if ((i & 31) == 31 && over()) yield return null;
            }
            // A segment is left to the other road only if its middle is under one too.
            for (int i = 0; i + 1 < n; i++)
                if (pc.Covered[i] && pc.Covered[i + 1] && !UnderAnother((pc.Points[i] + pc.Points[i + 1]) * 0.5, pc, (pc.Heights[i] + pc.Heights[i + 1]) * 0.5, index, near2))
                    pc.Covered[i + 1] = false;
        }

        static bool UnderAnother(double2 p, NetPiece me, double y, SegIndex index, List<(int piece, int k)> near)
        {
            index.Near(p, index.MaxFlat, near);
            foreach (var (qi, k) in near)
            {
                var q = index.Pieces[qi];
                if (q.Way == me.Way || q.Bridge[k] && q.Bridge[k + 1] || q.Tunnel == TunnelKind.Tube || !Outranks(q, me)) continue;
                double2 a = q.Points[k], b = q.Points[k + 1], ab = b - a;
                double l2 = math.lengthsq(ab);
                if (l2 == 0) continue;
                double t = math.dot(p - a, ab) / l2;
                if (t < 0 || t > 1) continue;
                double len = math.sqrt(l2);
                if (t * len < EndMargin && k == 0 && q.StartsWayEnd || (1 - t) * len < EndMargin && k + 2 == q.Points.Count && q.EndsWayEnd) continue;
                if (math.distance(p, a + ab * t) <= RoadConstants.FlatHalf(q.Spec.Half) && math.abs(math.lerp(q.Heights[k], q.Heights[k + 1], t) - y) < CoverStep) return true;
            }
            return false;
        }

        /// <summary>N302 sight flags of a two-way road at ≥ 70 km/h (<see cref="RoadGraph.SightFlags"/>), warning lines before public junctions.</summary>
        static void Sight(NetPiece pc, HashSet<long> publicJunctions)
        {
            var way = pc.Raw;
            int oneway = pc.Ring ? 1 : RoadGraph.OnewayOf(way);
            if (oneway != 0) return;
            int sk = way.Maxspeed > 0 ? way.Maxspeed : RoadMarkings.DefaultKmh(way.Kind);
            if (sk < 70) return;
            pc.Sight = RoadGraph.SightFlags(pc.Points, pc.Heights, sk); pc.SightKmh = sk;
            RoadGraph.BeforeJunctions(pc.Sight, pc.Points, pc.Nodes, publicJunctions, sk);
        }
    }
}
