using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>A road query that knows a way's one-way sense: +1 along the way, −1 against it, 0 two-way (RoadGraph; SignalPlacement's exit-only arms).</summary>
    public interface IWayOneway { int WayOneway(long way); }

    /// <summary>How a plant behaves: a cycling junction or crossing, normally dark (red flash only when switched on), amber flash.</summary>
    public enum PlantKind : byte { Cycle, Dark, AmberFlash }

    /// <summary>One head on a pole: its kind, lamps, the conflict group it follows and the direction it faces (E, N).</summary>
    public sealed class PlacedHead
    {
        public SignalHeadKind Kind;
        public int Lamps;
        public int Group;
        public double2 Facing;
    }

    /// <summary>A signal pole beside the road (or a mast arm over it) and its heads.</summary>
    public sealed class SignalPole
    {
        public long Id;
        public Utm33 Position;
        /// <summary>Unit (E, N) from the foot to the nearest road's centre line.</summary>
        public double2 ToRoad;
        /// <summary>Over the road (gantry, half gantry, hung): the arm's reach from the pole to the heads; 0 for a plain pole.</summary>
        public float Arm;
        /// <summary>Made up for a plant NVDB registers without points.</summary>
        public bool Synthesized;
        public readonly List<PlacedHead> Heads = new List<PlacedHead>();
    }

    /// <summary>
    /// Where an approach must stop: across the road through <see cref="Point"/> (the centre line beside the pole), for traffic
    /// moving along <see cref="Dir"/>, <see cref="Half"/> m to either side of the centre line.
    /// </summary>
    public struct StopLine
    {
        public double2 Point, Dir;
        public float Half;
        public int Group;
    }

    /// <summary>
    /// One signal controller as the game runs it: poles, stop lines and its cycle. NVDB often splits one junction into several
    /// plants (one per pole, a plant without points beside its points without a plant); <see cref="SignalPlacement"/> joins them
    /// into one controller, so <see cref="Id"/> is the lowest registered plant id among them (or the orphan points' cluster id).
    /// </summary>
    public sealed class TrafficPlant
    {
        public long Id;
        public PlantKind Kind;
        public string Use;
        public double2 Centre;
        public float Offset;
        public SignalTiming Timing = SignalTiming.Junction;
        /// <summary>A dark plant's red flash is on (an incident; the tests switch it).</summary>
        public bool Flashing;
        /// <summary>The flash has only begun (a level crossing whose barriers still stand up): who is too near to stop drives on, no penalty.</summary>
        public bool Warning;
        public readonly List<SignalPole> Poles = new List<SignalPole>();
        public readonly List<StopLine> Lines = new List<StopLine>();
    }

    /// <summary>
    /// NVDB signal plants → poles, heads and stop lines beside the drawn roads. A plant's points stand where NVDB has them,
    /// unless that is on a road's flat band (carriageway + shoulder): then the pole moves straight out to
    /// <see cref="Clear"/> m beyond it (between roads drawn close together, onto a shoulder just outside the carriageway). NVDB has no usable facing (Retning is set on a handful of heads), so a vehicle head faces
    /// the traffic that approaches the plant's centre along the pole's nearest road; near the centre (and at a pedestrian
    /// crossing) the traffic that keeps right past the pole. A pedestrian head faces across that road. The vehicle heads fall
    /// into two conflict groups by their approach's axis (<see cref="GroupAxes"/>); pedestrians walk while the road they
    /// cross is red. A plant without registered points gets one pole per road arm found around its centre, on the right of the
    /// approaching traffic. Cycling plants and point clusters whose centres lie within <see cref="JoinRadius"/> m of each other
    /// (single linkage) are one junction in NVDB's pieces (plants without points beside their points without a plant, one
    /// plant per pole) and run as one controller: one offset, one pair of groups, made-up poles only when none of them has
    /// registered points. Lane signals (1090) are not drawn; points in a tunnel are skipped. A controller belongs to the tile
    /// its centre is in. Pure (tests).
    /// </summary>
    public static class SignalPlacement
    {
        /// <summary>A pole on a flat band moves out to this many metres beyond it.</summary>
        public const double Clear = 0.6;
        /// <summary>Where no spot beyond the shoulders is free: this far outside the carriageway, on the shoulder.</summary>
        public const double ShoulderClear = 0.4;
        /// <summary>Points without a plant within this distance of each other form one plant.</summary>
        public const double OrphanJoin = 40;
        /// <summary>Points without a plant this close to a cycling plant registered without points are its poles (2026-12-12: 90 % of such points lie within 30 m).</summary>
        public const double AdoptReach = 30;
        /// <summary>Cycling plants (and orphan clusters) whose centres are within this distance (single linkage) run as one controller.</summary>
        public const double JoinRadius = 30;
        /// <summary>A pole further than this from every drawn road is not drawn (the signal is for a road the game does not have).</summary>
        public const double SearchRadius = 25;
        /// <summary>Farther than this along the road from the centre, a junction pole's heads face the traffic approaching the centre.</summary>
        public const double ApproachMin = 5;
        /// <summary>Synthesized poles: arms are looked for at this radius around the centre; the poles stand this far out.</summary>
        public const double ArmProbe = 16, JunctionStop = 12, CrossingStop = 6;
        /// <summary>A gantry arm reaches over the near lane's centre, within these lengths (a pole far from its road keeps a short arm).</summary>
        public const float OverheadArmMin = 1.5f, OverheadArmMax = 8f;

        static readonly HashSet<string> DarkUses = new HashSet<string> { "Tunnel", "Jernbane", "Utrykningsstasjon", "Bru", "Bevegelig bru", "Ferjekai", "Ferjeleie" };
        static readonly HashSet<string> Overhead = new HashSet<string> { "Helportal", "Halvportal", "Henger i tak/kabelbro", "Skiltbjelke/gitterdrager i tak", "Wirestrekk" };

        public struct Stats { public int Plants, Poles, Synthesized, Dark, NoRoad, InTunnel, OnRoad, LaneOnly, Skipped, Merged, Stacked, Moved, Dropped, Far; }

        /// <summary>The kind of a plant from its Bruksområde and heads; null when nothing of it is drawn (lane signals only).</summary>
        public static PlantKind? Classify(string use, IEnumerable<SignalHeadKind> heads)
        {
            if (use != null && DarkUses.Contains(use)) return PlantKind.Dark;
            bool cycle = false, red = false, amber = false, any = false;
            foreach (var k in heads)
            {
                any = true;
                if (k == SignalHeadKind.Main || k == SignalHeadKind.Pedestrian || k == SignalHeadKind.Bicycle || k >= SignalHeadKind.ArrowLeft && k <= SignalHeadKind.ArrowRight) cycle = true;
                else if (k == SignalHeadKind.RedFlash) red = true;
                else if (k == SignalHeadKind.AmberFlash) amber = true;
            }
            if (cycle) return PlantKind.Cycle;
            if (red) return PlantKind.Dark;
            if (amber || use == "Gult blinksignal" || use == "Annen fare") return PlantKind.AmberFlash;
            if (use == "Kjørefeltsignal") return null;
            return any ? (PlantKind?)null : PlantKind.Cycle;
        }

        /// <summary>
        /// The plants of <paramref name="set"/> whose centre is inside <paramref name="bounds"/>. <paramref name="inTunnel"/>: a
        /// road tunnel at a point (TileWorld.TunnelAt), may be null.
        /// </summary>
        public static List<TrafficPlant> Place(SignalSet set, IRoadQuery roads, Bounds25833 bounds, Func<Utm33, bool> inTunnel, out Stats stats)
        {
            stats = default;
            var output = new List<TrafficPlant>();
            if (set == null || roads == null) return output;
            var plants = new Dictionary<long, SignalPlant>(LongKeys.Comparer);
            foreach (var p in set.Plants) plants[p.Id] = p;
            // points by plant; points without one go to the plant registered without points beside them (NVDB often keeps
            // the junction's plant and its poles unrelated), else cluster into plants of their own
            var groups = new SortedDictionary<long, List<SignalPoint>>();
            var orphans = new List<SignalPoint>();
            foreach (var pt in set.Points)
            {
                if (pt.PlantId == 0) { orphans.Add(pt); continue; }
                if (!groups.TryGetValue(pt.PlantId, out var l)) groups[pt.PlantId] = l = new List<SignalPoint>();
                l.Add(pt);
            }
            orphans = Adopt(orphans, set.Plants, groups);
            foreach (var cluster in Cluster(orphans)) groups[-cluster[0].Id] = cluster;
            foreach (var p in set.Plants) if (!groups.ContainsKey(p.Id)) groups[p.Id] = new List<SignalPoint>();
            var units = new List<Unit>();
            foreach (var kv in groups)
            {
                plants.TryGetValue(kv.Key, out var info);
                var pts = kv.Value;
                pts.Sort((a, b) => a.Id.CompareTo(b.Id));
                double2 centre;
                if (pts.Count > 0) { centre = double2.zero; foreach (var pt in pts) centre += P(pt.Position); centre /= pts.Count; }
                else if (info != null && info.Geometry.Count > 0) { centre = double2.zero; foreach (var g in info.Geometry) centre += P(g); centre /= info.Geometry.Count; }
                else continue;
                var headKinds = new List<SignalHeadKind>();
                foreach (var pt in pts) foreach (var h in pt.Heads) headKinds.Add(h.Kind);
                var kind = Classify(info?.Use, headKinds);
                if (kind == null) { if (bounds.Contains(new Utm33(centre.x, centre.y))) stats.LaneOnly++; continue; }
                if (kind == PlantKind.Cycle) stats.Stacked += DropStacks(pts);
                units.Add(new Unit { Id = kv.Key, Use = info?.Use, Points = pts, Centre = centre, Kind = kind.Value });
            }
            foreach (var members in Join(units))
            {
                var lead = members[0];
                int real = 0;
                double2 centre = double2.zero;
                foreach (var m in members) foreach (var pt in m.Points) { centre += P(pt.Position); real++; }
                if (real > 0) centre /= real;
                else { foreach (var m in members) centre += m.Centre; centre /= members.Count; }
                if (!bounds.Contains(new Utm33(centre.x, centre.y))) continue;
                long id = lead.Id;
                string use = null;
                foreach (var m in members)
                {
                    if (m.Id > 0 && (id < 0 || m.Id < id)) id = m.Id;   // the lowest registered plant id, else the orphan cluster's
                    if (m.Use != null && (use == null || m.Use == "Vegkryss")) use = m.Use;
                }
                var plant = new TrafficPlant { Id = id, Kind = lead.Kind, Use = use, Centre = centre, Offset = SignalCycle.Offset(id) };
                if (real > 0)
                {
                    // A plant of one pole faces its traffic towards the junction's centre; a plant of several poles towards its own.
                    foreach (var m in members) if (m.Points.Count > 0) PlacePoints(plant, m.Points, m.Use, m.Points.Count > 1 ? m.Centre : centre, roads, inTunnel, ref stats);
                }
                else if (plant.Kind == PlantKind.Cycle && use == "Gangfelt") Synthesize(plant, roads, inTunnel, ref stats);
                if (plant.Kind == PlantKind.Cycle && use != "Gangfelt") { if (ByApproach) PerApproach(plant, roads, inTunnel, ref stats); else if (real == 0) Synthesize(plant, roads, inTunnel, ref stats); }
                if (plant.Poles.Count == 0) { stats.Skipped++; continue; }
                AssignGroups(plant);
                output.Add(plant);
                stats.Plants++;
                if (plant.Kind == PlantKind.Dark) stats.Dark++;
            }
            // Across plants: a made-up pole within SynthClear of a registered one, or a registered pole within SamePole of another plant's,
            // is the same pole (owner 2026-12-14; Ålesund: a made-up plant beside a registered one).
            int merged = 0;
            for (int a = 0; a < output.Count; a++)
                for (int b = 0; b < output.Count; b++)
                {
                    if (a == b) continue;
                    output[b].Poles.RemoveAll(pb =>
                    {
                        foreach (var pa in output[a].Poles)
                        {
                            double d = math.distance(P(pa.Position), P(pb.Position));
                            if (pb.Synthesized && !pa.Synthesized && d < SynthClear || !pb.Synthesized && !pa.Synthesized && b > a && d < SamePole) { merged++; return true; }
                        }
                        return false;
                    });
                }
            stats.Merged += merged + MergeSameApproach(output, roads);
            output.RemoveAll(pl => pl.Poles.Count == 0);
            return output;
        }

        /// <summary>Two vehicle poles closer than this (m), on the same side of the road, with a head facing the same way, are one (owner rule: no duplicate objects).</summary>
        public const double SameApproach = 8;

        /// <summary>
        /// Owner rule "no duplicate objects" (2026-12-18): two vehicle poles of any plants within <see cref="SameApproach"/> m of each
        /// other, on the same side of their road, with a vehicle head facing the same way (within 20°), show the same traffic the same
        /// light: one pole. The registered pole stays (else the one with more heads, else the first); the other's heads move onto it
        /// (one per kind and facing). Poles facing different streets at one corner (a junction mast), and poles beside two different
        /// roads (a slip lane by its main road) are not touched. Returns the
        /// number removed.
        /// </summary>
        static int MergeSameApproach(List<TrafficPlant> plants, IRoadQuery roads)
        {
            long RoadOf(SignalPole p) => roads.Nearest(p.Position, SearchRadius, RoadLayer.Ground, out var h) ? h.Id : 0;
            var road = new Dictionary<SignalPole, long>();
            var all = new List<(TrafficPlant plant, SignalPole pole)>();
            foreach (var pl in plants) foreach (var po in pl.Poles) all.Add((pl, po));
            var gone = new HashSet<SignalPole>();
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                {
                    var a = all[i].pole; var b = all[j].pole;
                    if (gone.Contains(a) || gone.Contains(b)) continue;
                    if (math.distance(P(a.Position), P(b.Position)) >= SameApproach || math.dot(a.ToRoad, b.ToRoad) <= 0 || !SharesFacing(a, b)) continue;
                    if (!road.TryGetValue(a, out var ra)) road[a] = ra = RoadOf(a);
                    if (!road.TryGetValue(b, out var rb)) road[b] = rb = RoadOf(b);
                    if (ra != rb) continue;   // beside two roads (a slip lane by the main road): each street's own light
                    bool keepA = a.Synthesized != b.Synthesized ? !a.Synthesized : a.Heads.Count >= b.Heads.Count;
                    var keep = keepA ? a : b; var drop = keepA ? b : a;
                    foreach (var h in drop.Heads)
                        if (!keep.Heads.Exists(k => k.Kind == h.Kind && math.dot(k.Facing, h.Facing) > 0.99)) keep.Heads.Add(h);
                    keep.Heads.Sort((u, v) => u.Kind.CompareTo(v.Kind));
                    gone.Add(drop);
                }
            foreach (var pl in plants) pl.Poles.RemoveAll(gone.Contains);
            return gone.Count;
        }

        static bool SharesFacing(SignalPole a, SignalPole b)
        {
            foreach (var ha in a.Heads) if (Vehicle(ha.Kind)) foreach (var hb in b.Heads)
                if (Vehicle(hb.Kind) && math.dot(math.normalizesafe(ha.Facing), math.normalizesafe(hb.Facing)) > 0.94) return true;
            return false;
        }

        /// <summary>
        /// More vehicle heads than this at one spot (one approach shows a main head and at most three arrows) is not a pole (PreviewSignals.cs keeps a copy):
        /// NVDB has registered the junction's points at one placeholder position (Smestad X160, Oslo, 59.9356 10.6913:
        /// 5 points, 8 heads at one coordinate were drawn as 8 heads side by side; owner 2026-12-16).
        /// </summary>
        public const int MaxPoleHeads = 4;

        /// <summary>
        /// Removes from <paramref name="pts"/> every stack of two or more points within <see cref="SamePole"/> m of each other that
        /// carries more than <see cref="MaxPoleHeads"/> vehicle heads (a placeholder position, not a pole); returns how many
        /// points went. A plant left without points gets its poles made up per arm (<see cref="Synthesize"/>).
        /// </summary>
        static int DropStacks(List<SignalPoint> pts)
        {
            var drop = new HashSet<SignalPoint>();
            foreach (var a in pts)
            {
                if (drop.Contains(a)) continue;
                var stack = pts.FindAll(b => math.distance(P(a.Position), P(b.Position)) < SamePole);
                int heads = 0;
                foreach (var b in stack) foreach (var h in b.Heads) if (h.Kind == SignalHeadKind.Main || h.Kind >= SignalHeadKind.ArrowLeft && h.Kind <= SignalHeadKind.ArrowRight) heads++;
                if (stack.Count >= 2 && heads > MaxPoleHeads) foreach (var b in stack) drop.Add(b);
            }
            pts.RemoveAll(drop.Contains);
            return drop.Count;
        }

        /// <summary>Signal points closer than this (m) are one pole (owner 2026-12-14).</summary>
        public const double SamePole = 1.5;
        /// <summary>A made-up pole is not put within this (m) of a registered one.</summary>
        public const double SynthClear = 5;

        /// <summary>A registered plant with its points, a cluster of points without a plant, or a plant without points.</summary>
        sealed class Unit
        {
            public long Id;
            public string Use;
            public List<SignalPoint> Points;
            public double2 Centre;
            public PlantKind Kind;
        }

        /// <summary>
        /// The controllers: cycling units whose centres are within <see cref="JoinRadius"/> m of each other (single linkage)
        /// together, every other unit alone; each in the units' order (by id), ordered by its first unit.
        /// </summary>
        static List<List<Unit>> Join(List<Unit> units)
        {
            var parent = new int[units.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            for (int i = 0; i < units.Count; i++)
            {
                if (units[i].Kind != PlantKind.Cycle) continue;
                for (int j = i + 1; j < units.Count; j++)
                    if (units[j].Kind == PlantKind.Cycle && math.distance(units[i].Centre, units[j].Centre) <= JoinRadius)
                    { int a = Find(i), b = Find(j); if (a != b) parent[math.max(a, b)] = math.min(a, b); }
            }
            var byRoot = new SortedDictionary<int, List<Unit>>();
            for (int i = 0; i < units.Count; i++) { int r = Find(i); if (!byRoot.TryGetValue(r, out var l)) byRoot[r] = l = new List<Unit>(); l.Add(units[i]); }
            return new List<List<Unit>>(byRoot.Values);
        }

        /// <summary>
        /// Each orphan point within <see cref="AdoptReach"/> m of a cycling plant registered without points (at its geometry's
        /// mean) goes to the nearest such plant in <paramref name="groups"/>; the points left are returned.
        /// </summary>
        static List<SignalPoint> Adopt(List<SignalPoint> orphans, List<SignalPlant> plants, SortedDictionary<long, List<SignalPoint>> groups)
        {
            var seeds = new List<(long id, double2 at)>();
            foreach (var p in plants)
            {
                if (groups.ContainsKey(p.Id) || p.Geometry.Count == 0 || Classify(p.Use, Array.Empty<SignalHeadKind>()) != PlantKind.Cycle) continue;
                double2 c = double2.zero; foreach (var g in p.Geometry) c += P(g);
                seeds.Add((p.Id, c / p.Geometry.Count));
            }
            if (seeds.Count == 0) return orphans;
            seeds.Sort((a, b) => a.id.CompareTo(b.id));
            var left = new List<SignalPoint>();
            var adopted = new Dictionary<long, List<SignalPoint>>(LongKeys.Comparer);
            foreach (var pt in orphans)
            {
                long best = 0; double bestD = AdoptReach;
                foreach (var (id, at) in seeds) { double d = math.distance(at, P(pt.Position)); if (d <= bestD && (best == 0 || d < bestD)) { best = id; bestD = d; } }
                if (best == 0) { left.Add(pt); continue; }
                if (!adopted.TryGetValue(best, out var l)) adopted[best] = l = new List<SignalPoint>();
                l.Add(pt);
            }
            foreach (var kv in adopted) groups[kv.Key] = kv.Value;
            return left;
        }

        /// <summary>Single-linkage clusters of points within <see cref="OrphanJoin"/> m, each sorted by id, ordered by their first id.</summary>
        static List<List<SignalPoint>> Cluster(List<SignalPoint> pts)
        {
            pts.Sort((a, b) => a.Id.CompareTo(b.Id));
            var parent = new int[pts.Count];
            for (int i = 0; i < parent.Length; i++) parent[i] = i;
            int Find(int i) { while (parent[i] != i) i = parent[i] = parent[parent[i]]; return i; }
            for (int i = 0; i < pts.Count; i++)
                for (int j = i + 1; j < pts.Count; j++)
                    if (math.distance(P(pts[i].Position), P(pts[j].Position)) <= OrphanJoin) { int a = Find(i), b = Find(j); if (a != b) parent[math.max(a, b)] = math.min(a, b); }
            var byRoot = new SortedDictionary<int, List<SignalPoint>>();
            for (int i = 0; i < pts.Count; i++) { int r = Find(i); if (!byRoot.TryGetValue(r, out var l)) byRoot[r] = l = new List<SignalPoint>(); l.Add(pts[i]); }
            return new List<List<SignalPoint>>(byRoot.Values);
        }

        /// <summary>
        /// One unit's registered points as poles of <paramref name="plant"/>: <paramref name="use"/> is the unit's own
        /// Bruksområde (heads made up for a point without any, the crossing rule), <paramref name="centre"/> the point its
        /// junction poles face the traffic towards.
        /// </summary>
        static void PlacePoints(TrafficPlant plant, List<SignalPoint> pts, string use, double2 centre, IRoadQuery roads, Func<Utm33, bool> inTunnel, ref Stats stats)
        {
            foreach (var pt in pts)
            {
                var heads = new List<SignalHead>();
                foreach (var h in pt.Heads) if (h.Kind != SignalHeadKind.Lane) heads.Add(h);
                if (heads.Count == 0 && pt.Heads.Count > 0) { stats.LaneOnly++; continue; }
                if (heads.Count == 0)   // registered without heads: what such a plant usually has there
                {
                    if (plant.Kind == PlantKind.Dark) heads.Add(new SignalHead { Kind = SignalHeadKind.RedFlash, Lamps = 2 });
                    else if (plant.Kind == PlantKind.AmberFlash) heads.Add(new SignalHead { Kind = SignalHeadKind.AmberFlash, Lamps = 1 });
                    else
                    {
                        heads.Add(new SignalHead { Kind = SignalHeadKind.Main, Lamps = 3 });
                        if (use == "Gangfelt") heads.Add(new SignalHead { Kind = SignalHeadKind.Pedestrian, Lamps = 2 });
                    }
                }
                var q = P(pt.Position);
                if (inTunnel != null && inTunnel(pt.Position)) { stats.InTunnel++; continue; }
                if (!Seat(ref q, roads, out var hit)) { stats.NoRoad++; continue; }
                if (hit.Distance < 0) { stats.OnRoad++; continue; }
                // Owner 2026-12-14: one pole per position — NVDB registers several heads of one pole as several points.
                SignalPole same = null;
                foreach (var other in plant.Poles) if (math.distance(P(other.Position), q) < SamePole) { same = other; break; }
                var pole = same ?? MakePole(plant, pt.Id, q, hit, pt.Mount != null && Overhead.Contains(pt.Mount));
                foreach (var h in heads) pole.Heads.Add(new PlacedHead { Kind = h.Kind, Lamps = h.Lamps });
                AddLine(plant, pole, hit, centre, use == "Gangfelt");
                if (same != null) { stats.Merged++; continue; }
                plant.Poles.Add(pole);
                stats.Poles++;
            }
        }

        /// <summary>
        /// Moves <paramref name="q"/> off any road's flat band (straight out from the nearest centre line, up to three times for
        /// corners; where that finds no room, onto a shoulder <see cref="ShoulderClear"/> m outside the carriageway); false when no ground road is within <see cref="SearchRadius"/>. <paramref name="hit"/>: the nearest road at
        /// the final spot (Distance −1 when the spot stayed on a band).
        /// </summary>
        static bool Seat(ref double2 q, IRoadQuery roads, out RoadHit hit)
        {
            var start = q;
            if (!SeatOutside(ref q, roads, false, out hit)) return false;
            if (hit.Distance >= 0) return true;
            // Between two roads drawn close together (a traffic island, a narrow corner) there may be no room beyond both
            // shoulders: then outside both carriageways, on a shoulder.
            q = start;
            if (SeatOutside(ref q, roads, true, out var onShoulder) && onShoulder.Distance >= 0) { hit = onShoulder; return true; }
            q = start;
            return true;
        }

        static bool SeatOutside(ref double2 q, IRoadQuery roads, bool shoulderOk, out RoadHit hit)
        {
            for (int i = 0; ; i++)
            {
                if (!roads.Nearest(new Utm33(q.x, q.y), SearchRadius, RoadLayer.Ground, out hit)) return false;
                double min = shoulderOk ? hit.Half + ShoulderClear : RoadConstants.FlatHalf(hit.Half) + Clear;
                if (hit.Distance >= min - 0.05) return true;
                if (i == 3) { hit.Distance = -1; return true; }
                var off = q - hit.Point;
                double2 t = math.normalizesafe(hit.Tangent, new double2(1, 0));
                double2 outward = math.length(off) > 0.05 ? math.normalize(off) : new double2(-t.y, t.x);
                q = hit.Point + outward * min;
            }
        }

        static SignalPole MakePole(TrafficPlant plant, long id, double2 q, RoadHit hit, bool overhead)
        {
            var toRoad = math.normalizesafe(hit.Point - q, new double2(1, 0));
            var pole = new SignalPole { Id = id, Position = new Utm33(q.x, q.y), ToRoad = toRoad };
            if (overhead) pole.Arm = math.clamp((float)(math.distance(q, hit.Point) - hit.Half / 2), OverheadArmMin, OverheadArmMax);
            return pole;
        }

        /// <summary>
        /// The direction (E, N) of the traffic a pole beside <paramref name="hit"/>'s road at <paramref name="q"/> controls: towards
        /// the plant's centre along the road when the pole stands more than <see cref="ApproachMin"/> m from it along the road (a
        /// junction approach), else the traffic that has the pole on its right.
        /// </summary>
        public static double2 Approach(double2 q, RoadHit hit, double2 centre, bool crossing)
        {
            double2 t = math.normalizesafe(hit.Tangent, new double2(1, 0));
            double along = math.dot(centre - hit.Point, t);
            if (!crossing && math.abs(along) > ApproachMin) return along > 0 ? t : -t;
            double right = math.dot(q - hit.Point, new double2(t.y, -t.x));
            return right >= 0 ? t : -t;
        }

        static void AddLine(TrafficPlant plant, SignalPole pole, RoadHit hit, double2 centre, bool crossing)
        {
            var q = P(pole.Position);
            var d = Approach(q, hit, centre, crossing);
            bool stops = false;
            foreach (var h in pole.Heads)
            {
                h.Facing = h.Kind == SignalHeadKind.Pedestrian ? pole.ToRoad : -d;
                if (h.Kind == SignalHeadKind.Main || h.Kind == SignalHeadKind.RedFlash || h.Kind >= SignalHeadKind.ArrowLeft && h.Kind <= SignalHeadKind.ArrowRight) stops = true;
            }
            // One head per kind and facing on a pole: NVDB's copies of a head (or its points registered twice) are drawn once.
            for (int i = pole.Heads.Count - 1; i > 0; i--)
                for (int j = 0; j < i; j++)
                    if (pole.Heads[j].Kind == pole.Heads[i].Kind && math.dot(pole.Heads[j].Facing, pole.Heads[i].Facing) > 0.99) { pole.Heads.RemoveAt(i); break; }
            if (stops && !plant.Lines.Exists(l => math.distance(l.Point, hit.Point) < 0.5 && math.dot(l.Dir, d) > 0.99))
                plant.Lines.Add(new StopLine { Point = hit.Point, Dir = d, Half = RoadConstants.FlatHalf(hit.Half) + 0.5f, Group = -1 });
            pole.Heads.Sort((a, b) => a.Kind.CompareTo(b.Kind));
        }

        /// <summary>One incoming street of a junction: traffic moves along <see cref="Dir"/> to the stop line at <see cref="Stop"/>; its pole spot is <see cref="Pole"/> (right-hand side, off the band).</summary>
        public struct Inbound
        {
            public double2 Stop, Dir, Pole;
            public float Half;
            public long Way;
            /// <summary>2+ lanes in on a one-way carriageway (a dual carriageway's half: the median is on its left).</summary>
            public bool Wide;
        }

        /// <summary>Poles by approach (<see cref="PerApproach"/>); false: as registered (the A/B of <c>-previewSignalsOff</c>).</summary>
        public static bool ByApproach = true;

        /// <summary>A registered pole this far (m) from an approach's pole spot, on its right-hand side, stands on that approach.</summary>
        public const double OnApproach = 15;
        /// <summary>A far-side signal stands at least this far (m) from every near-side pole of its junction.</summary>
        public const double FarApart = 8;
        /// <summary>A one-way carriageway this wide (half, m) has 2+ lanes in: a second pole on its left (the median).</summary>
        public const float WideHalf = 3.5f;

        /// <summary>
        /// The incoming streets around <paramref name="centre"/>: the road arms (sampled every 10° at <see cref="ArmProbe"/> m, a road
        /// there running roughly towards the centre), without exit-only one-way arms, each with its stop line set back from the
        /// conflict area (<see cref="JunctionStop"/> m, or the widest crossing road's half + 5 m) and its pole spot on the right.
        /// </summary>
        public static List<Inbound> Approaches(double2 c, IRoadQuery roads)
        {
            var arms = new List<double2>();
            float widest = 0;
            for (int k = 0; k < 36; k++)
            {
                double a = k * math.PI / 18;
                var u = new double2(math.cos(a), math.sin(a));
                if (!roads.Nearest(new Utm33(c.x + u.x * ArmProbe, c.y + u.y * ArmProbe), 4, RoadLayer.Ground, out var h)) continue;
                var radial = math.normalizesafe(h.Point - c);
                if (math.abs(math.dot(radial, math.normalizesafe(h.Tangent))) < 0.8) continue;
                widest = math.max(widest, h.Half);
                bool same = false;
                foreach (var r in arms) if (math.dot(r, radial) > 0.9) { same = true; break; }
                if (!same) arms.Add(radial);
            }
            var graph = roads as IWayOneway;
            double reach = math.max(JunctionStop, widest + 5);
            var output = new List<Inbound>();
            foreach (var arm in arms)
            {
                var probe = c + arm * reach;
                if (!roads.Nearest(new Utm33(probe.x, probe.y), 6, RoadLayer.Ground, out var h)) continue;
                double2 t = math.normalizesafe(h.Tangent, new double2(1, 0));
                double2 d = math.dot(t, -arm) >= 0 ? t : -t;   // towards the centre
                int oneway = graph?.WayOneway(h.Id) ?? 0;
                if (oneway != 0 && math.dot(t * oneway, d) < 0) continue;   // exit only: no signal
                var pole = h.Point + new double2(d.y, -d.x) * (RoadConstants.FlatHalf(h.Half) + 1.0);
                output.Add(new Inbound { Stop = h.Point, Dir = d, Pole = pole, Half = h.Half, Way = h.Id, Wide = oneway != 0 && h.Half >= WideHalf });
            }
            return output;
        }

        /// <summary>
        /// Whether <paramref name="q"/> stands where <paramref name="a"/>'s far-side signal stands: across the junction (beyond its centre
        /// <paramref name="c"/>, at most the stop line's distance + <see cref="OnApproach"/> m on), either side of the approach's
        /// line within the road's band + 8 m.
        /// </summary>
        public static bool FarSide(Inbound a, double2 c, double2 q)
        {
            double along = math.dot(q - c, a.Dir), lateral = math.dot(q - c, new double2(a.Dir.y, -a.Dir.x));
            return along > 3 && along <= math.distance(a.Stop, c) + OnApproach && math.abs(lateral) <= RoadConstants.FlatHalf(a.Half) + 8;
        }

        /// <summary>Whether <paramref name="q"/> stands on <paramref name="a"/>: within <see cref="OnApproach"/> m of its pole spot, on its right-hand side.</summary>
        public static bool OnRight(Inbound a, double2 q) => math.distance(q, a.Pole) <= OnApproach && math.dot(q - a.Stop, new double2(a.Dir.y, -a.Dir.x)) > 0;

        static bool Vehicle(SignalHeadKind k) => k == SignalHeadKind.Main || k == SignalHeadKind.Bicycle || k >= SignalHeadKind.ArrowLeft && k <= SignalHeadKind.ArrowRight;

        /// <summary>
        /// Owner 2026-12-16 ("traffic lights along each incoming street"): a junction's poles by approach. Per incoming street the
        /// registered vehicle pole nearest its pole spot on the right (within <see cref="OnApproach"/> m) stays and faces it, a
        /// pedestrian-only pole by its stop line stays (one each side), and a wide one-way approach keeps or gets a second pole on its left (the
        /// median). A vehicle pole on no approach moves to the nearest approach still without one, else goes (as do second vehicle
        /// poles on one approach: near-duplicates), unless it is the approach's far-side signal across the junction (<see cref="FarSide"/>,
        /// owner 2026-12-17: kept, at most one, never made up); an approach still without one gets a made-up pole. Stop lines: one per approach.
        /// With fewer than three incoming streets (a crossing or a signal along a road) the poles stay as registered.
        /// </summary>
        static void PerApproach(TrafficPlant plant, IRoadQuery roads, Func<Utm33, bool> inTunnel, ref Stats stats)
        {
            var apps = Approaches(plant.Centre, roads);
            // fewer than three incoming streets: a signal along a road (a crossing, a narrowing), not a junction: as registered
            if (apps.Count < 3) { if (plant.Poles.Count == 0) Synthesize(plant, roads, inTunnel, ref stats); return; }
            var order = new Dictionary<SignalPole, int>();
            for (int i = 0; i < plant.Poles.Count; i++) order[plant.Poles[i]] = i;
            var right = new SignalPole[apps.Count]; var left = new SignalPole[apps.Count]; var far = new SignalPole[apps.Count];
            var ped = new SignalPole[apps.Count, 2];   // a pedestrian pole each side of the approach (both ends of its crossing)
            var spare = new List<SignalPole>();
            foreach (var pole in plant.Poles)
            {
                var q = P(pole.Position);
                bool veh = pole.Heads.Exists(h => Vehicle(h.Kind));
                int best = -1, bestL = -1; double bd = double.MaxValue, bdl = double.MaxValue;
                for (int i = 0; i < apps.Count; i++)
                {
                    double dd = math.distance(q, apps[i].Pole);
                    if (OnRight(apps[i], q)) { if (dd < bd) { bd = dd; best = i; } }
                    else if (apps[i].Wide && math.distance(q, apps[i].Stop) <= OnApproach && dd < bdl) { bdl = dd; bestL = i; }
                }
                if (!veh)
                {
                    int pi = -1; double pd = OnApproach;
                    for (int i = 0; i < apps.Count; i++) { double dd = math.distance(q, apps[i].Stop); if (dd <= pd) { pd = dd; pi = i; } }
                    int side = pi >= 0 && OnRight(apps[pi], q) ? 0 : 1;
                    if (pi >= 0 && ped[pi, side] == null) ped[pi, side] = pole; else stats.Dropped++;
                    continue;
                }
                if (best >= 0 && right[best] == null) right[best] = pole;
                else if (bestL >= 0 && left[bestL] == null) left[bestL] = pole;
                else if (best >= 0 && math.distance(q, apps[best].Pole) < math.distance(P(right[best].Position), apps[best].Pole)) { spare.Add(right[best]); right[best] = pole; }
                else spare.Add(pole);
            }
            // poles on no approach (or a second on one): NVDB's far-side signal of an approach (owner 2026-12-17: kept, never made
            // up) where it stands across the junction on that approach's right; else to the nearest approach still without a pole,
            // else dropped
            // NVDB's far-side signal of an approach across the junction stays where it is (owner 2026-12-17: kept, at most one per
            // approach, never made up); another spare goes to the nearest approach still without a pole, else is dropped
            var near = new List<SignalPole>();
            for (int i = 0; i < apps.Count; i++) { if (right[i] != null) near.Add(right[i]); if (left[i] != null) near.Add(left[i]); }
            foreach (var pole in spare)
            {
                int fi = -1; double fd = double.MaxValue;
                // a far-side signal stands apart from the near-side ones (a second pole beside one is a near-duplicate)
                bool apart = !near.Exists(n => math.distance(P(n.Position), P(pole.Position)) < FarApart);
                for (int i = 0; i < apps.Count && apart; i++)
                    if (far[i] == null && left[i] == null && FarSide(apps[i], plant.Centre, P(pole.Position)))
                    { double dd = math.distance(P(pole.Position), plant.Centre); if (dd < fd) { fd = dd; fi = i; } }
                if (fi >= 0) { far[fi] = pole; stats.Far++; continue; }
                int best = NearestMissing(apps, right, P(pole.Position));
                if (best < 0 || !MoveTo(pole, apps[best], roads)) { stats.Dropped++; continue; }
                right[best] = pole; stats.Moved++;
            }
            plant.Poles.Clear(); plant.Lines.Clear();
            // approaches in the order of their registered poles (made-up ones after), so the plant reads as NVDB lists it
            var key = new int[apps.Count]; var idx = new int[apps.Count];
            for (int i = 0; i < apps.Count; i++)
            {
                idx[i] = i; key[i] = int.MaxValue - apps.Count + i;
                foreach (var pole in new[] { right[i], left[i], far[i], ped[i, 0], ped[i, 1] }) if (pole != null && order.TryGetValue(pole, out var o)) key[i] = math.min(key[i], o);
            }
            Array.Sort(key, idx);
            foreach (int i in idx)
            {
                var a = apps[i];
                if (right[i] == null) right[i] = MadeUp(plant, a, a.Pole, i, false, roads, inTunnel, ref stats);
                if (a.Wide && left[i] == null) left[i] = MadeUp(plant, a, a.Stop + new double2(-a.Dir.y, a.Dir.x) * (RoadConstants.FlatHalf(a.Half) + 1.0), i + 64, true, roads, inTunnel, ref stats);
                foreach (var pole in new[] { right[i], left[i], far[i] })
                {
                    if (pole == null) continue;
                    foreach (var h in pole.Heads) h.Facing = Vehicle(h.Kind) ? -a.Dir : pole.ToRoad;
                    for (int x = pole.Heads.Count - 1; x > 0; x--)
                        for (int y = 0; y < x; y++)
                            if (pole.Heads[y].Kind == pole.Heads[x].Kind && math.dot(pole.Heads[y].Facing, pole.Heads[x].Facing) > 0.99) { pole.Heads.RemoveAt(x); break; }
                    pole.Heads.Sort((u, v) => u.Kind.CompareTo(v.Kind));
                    plant.Poles.Add(pole);
                }
                for (int sd = 0; sd < 2; sd++) if (ped[i, sd] != null) plant.Poles.Add(ped[i, sd]);
                plant.Lines.Add(new StopLine { Point = a.Stop, Dir = a.Dir, Half = RoadConstants.FlatHalf(a.Half) + 0.5f, Group = -1 });
            }
        }

        static int NearestMissing(List<Inbound> apps, SignalPole[] right, double2 q)
        {
            int best = -1; double bd = double.MaxValue;
            for (int i = 0; i < apps.Count; i++) if (right[i] == null) { double dd = math.distance(q, apps[i].Pole); if (dd < bd) { bd = dd; best = i; } }
            return best;
        }

        /// <summary>Moves a registered vehicle pole to <paramref name="a"/>'s pole spot (seated off the band), its pedestrian heads left behind; false without room.</summary>
        static bool MoveTo(SignalPole pole, Inbound a, IRoadQuery roads)
        {
            var q = a.Pole;
            if (!Seat(ref q, roads, out var hit) || hit.Distance < 0) return false;
            pole.Position = new Utm33(q.x, q.y); pole.ToRoad = math.normalizesafe(hit.Point - q, new double2(1, 0));
            pole.Heads.RemoveAll(h => !Vehicle(h.Kind));
            return true;
        }

        /// <summary>A made-up pole with one main head for approach <paramref name="a"/> at <paramref name="q"/> (seated off the band); null in a tunnel or without room.</summary>
        static SignalPole MadeUp(TrafficPlant plant, Inbound a, double2 q, int k, bool median, IRoadQuery roads, Func<Utm33, bool> inTunnel, ref Stats stats)
        {
            // a spot counts only where it still stands on the approach: on its right (the near-side pole), or by its stop line on the
            // left (the median pole); a seat pushed across another road elsewhere is no pole for this approach (2026-12-18)
            Func<double2, bool> onIt = p => median ? !OnRight(a, p) && math.distance(p, a.Stop) <= OnApproach : OnRight(a, p);
            // no room at the stop line (a traffic island, roads drawn close together): up to 8 m back along the approach
            RoadHit hit = default; bool seated = false, tunnel = false;
            var start = q;
            for (int back = 0; back <= 8 && !seated; back += 2)
            {
                q = start - a.Dir * back;
                if (inTunnel != null && inTunnel(new Utm33(q.x, q.y))) { tunnel = true; continue; }
                seated = Seat(ref q, roads, out hit) && hit.Distance >= 0 && onIt(q);
            }
            if (!seated) { if (tunnel) stats.InTunnel++; else stats.OnRoad++; return null; }
            var pole = new SignalPole { Id = -(Math.Abs(plant.Id) * 128 + k + 1), Position = new Utm33(q.x, q.y), ToRoad = math.normalizesafe(hit.Point - q, new double2(1, 0)), Synthesized = true };
            pole.Heads.Add(new PlacedHead { Kind = SignalHeadKind.Main, Lamps = 3, Facing = -a.Dir });
            stats.Poles++; stats.Synthesized++;
            return pole;
        }

        /// <summary>
        /// A plant NVDB registers without points: the road arms around its centre (sampled every 10° at <see cref="ArmProbe"/> m,
        /// a road there running roughly towards the centre) each get a pole on the right of the traffic approaching the centre,
        /// <see cref="JunctionStop"/> m out (<see cref="CrossingStop"/> m at a pedestrian crossing), with a main head (and a
        /// pedestrian head at a crossing).
        /// </summary>
        static void Synthesize(TrafficPlant plant, IRoadQuery roads, Func<Utm33, bool> inTunnel, ref Stats stats)
        {
            var c = plant.Centre;
            var arms = new List<double2>();
            for (int k = 0; k < 36; k++)
            {
                double a = k * math.PI / 18;
                var u = new double2(math.cos(a), math.sin(a));
                if (!roads.Nearest(new Utm33(c.x + u.x * ArmProbe, c.y + u.y * ArmProbe), 4, RoadLayer.Ground, out var h)) continue;
                var radial = math.normalizesafe(h.Point - c);
                if (math.abs(math.dot(radial, math.normalizesafe(h.Tangent))) < 0.8) continue;
                bool same = false;
                foreach (var r in arms) if (math.dot(r, radial) > 0.9) { same = true; break; }
                if (!same) arms.Add(radial);
            }
            bool crossing = plant.Use == "Gangfelt";
            double reach = crossing ? CrossingStop : JunctionStop;
            for (int i = 0; i < arms.Count; i++)
            {
                var probe = c + arms[i] * reach;
                if (!roads.Nearest(new Utm33(probe.x, probe.y), 6, RoadLayer.Ground, out var h)) continue;
                double2 t = math.normalizesafe(h.Tangent, new double2(1, 0));
                double2 d = math.dot(t, -arms[i]) >= 0 ? t : -t;   // towards the centre
                var q = h.Point + new double2(d.y, -d.x) * (RoadConstants.FlatHalf(h.Half) + 1.0);
                if (inTunnel != null && inTunnel(new Utm33(q.x, q.y))) { stats.InTunnel++; continue; }
                if (!Seat(ref q, roads, out var hit)) { stats.NoRoad++; continue; }
                if (hit.Distance < 0) { stats.OnRoad++; continue; }
                var pole = MakePole(plant, -(Math.Abs(plant.Id) * 16 + i + 1), q, h, false);
                pole.Synthesized = true;
                pole.Heads.Add(new PlacedHead { Kind = SignalHeadKind.Main, Lamps = 3, Facing = -d });
                if (crossing) pole.Heads.Add(new PlacedHead { Kind = SignalHeadKind.Pedestrian, Lamps = 2, Facing = pole.ToRoad });
                plant.Lines.Add(new StopLine { Point = h.Point, Dir = d, Half = RoadConstants.FlatHalf(h.Half) + 0.5f, Group = -1 });
                plant.Poles.Add(pole);
                stats.Poles++; stats.Synthesized++;
            }
        }

        /// <summary>
        /// Conflict groups: the axes of the stop lines (or, without any, of the vehicle heads) split into at most two groups
        /// (<see cref="GroupAxes"/>); every stop line and vehicle head takes the group whose axis is nearest its own, so heads
        /// that face one approach, and the opposite approach on the same road, always agree. A pedestrian head walks while the
        /// road it crosses is red: the group other than its pole's vehicle heads (without any, other than the road beside it).
        /// </summary>
        static void AssignGroups(TrafficPlant plant)
        {
            var angles = new List<double>();
            foreach (var l in plant.Lines) angles.Add(Doubled(l.Dir));
            if (angles.Count == 0)
                foreach (var pole in plant.Poles) foreach (var h in pole.Heads) if (h.Kind != SignalHeadKind.Pedestrian) angles.Add(Doubled(h.Facing));
            if (angles.Count == 0) foreach (var pole in plant.Poles) angles.Add(Doubled(new double2(-pole.ToRoad.y, pole.ToRoad.x)));
            var axes = GroupAxes(angles);
            for (int i = 0; i < plant.Lines.Count; i++) { var l = plant.Lines[i]; l.Group = NearestAxis(axes, Doubled(l.Dir)); plant.Lines[i] = l; }
            foreach (var pole in plant.Poles)
            {
                int road = -1;   // the group of the pole's vehicle heads: the traffic on the road the pedestrians cross
                foreach (var h in pole.Heads) if (h.Kind != SignalHeadKind.Pedestrian) { h.Group = NearestAxis(axes, Doubled(h.Facing)); if (road < 0) road = h.Group; }
                if (road < 0) road = NearestAxis(axes, Doubled(new double2(-pole.ToRoad.y, pole.ToRoad.x)));
                foreach (var h in pole.Heads) if (h.Kind == SignalHeadKind.Pedestrian) h.Group = 1 - road;
            }
        }

        /// <summary>
        /// The group axes (as doubled angles, so a direction and its opposite are one axis) of a controller's approach axes
        /// <paramref name="doubled"/>: one axis when they all lie within 45° of each other, else two, cut at the two widest gaps
        /// between them (a skewed or bent crossing splits by its roads, not by a fixed 45° from the first one). Axis 0 is the
        /// one of the first approach.
        /// </summary>
        public static double[] GroupAxes(List<double> doubled)
        {
            int n = doubled.Count;
            if (n == 0) return new[] { 0.0 };
            var s = new List<double>(doubled);
            s.Sort();
            const double Turn = 2 * math.PI_DBL;
            double Gap(int i) => i == n - 1 ? s[0] + Turn - s[n - 1] : s[i + 1] - s[i];
            int a = 0;
            for (int i = 1; i < n; i++) if (Gap(i) > Gap(a)) a = i;
            double[] axes;
            if (Turn - Gap(a) <= math.PI_DBL / 2) axes = new[] { Mid(s[(a + 1) % n], s[a]) };
            else
            {
                int b = a == 0 ? 1 : 0;
                for (int i = 0; i < n; i++) if (i != a && Gap(i) > Gap(b)) b = i;
                axes = new[] { Mid(s[(a + 1) % n], s[b]), Mid(s[(b + 1) % n], s[a]) };
                if (NearestAxis(axes, doubled[0]) == 1) axes = new[] { axes[1], axes[0] };
            }
            return axes;

            // the middle of the arc going up from `from` to `to` (doubled angles)
            double Mid(double from, double to) { double len = to - from; if (len < 0) len += Turn; return (from + len / 2) % Turn; }
        }

        /// <summary>The index of the axis nearest <paramref name="doubled"/> (ties: the lower).</summary>
        public static int NearestAxis(double[] axes, double doubled)
        {
            int best = 0; double bestD = double.MaxValue;
            for (int i = 0; i < axes.Length; i++)
            {
                double d = math.abs(doubled - axes[i]) % (2 * math.PI_DBL);
                d = math.min(d, 2 * math.PI_DBL - d);
                if (d < bestD - 1e-9) { bestD = d; best = i; }
            }
            return best;
        }

        /// <summary>The direction's angle doubled into [0, 2π): a direction and its opposite give the same value.</summary>
        public static double Doubled(double2 dir)
        {
            double a = 2 * math.atan2(dir.y, dir.x);
            a %= 2 * math.PI_DBL;
            return a < 0 ? a + 2 * math.PI_DBL : a;
        }

        static double2 P(Utm33 u) => new double2(u.E, u.N);
    }
}
