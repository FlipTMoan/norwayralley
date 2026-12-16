using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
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
        /// <summary>A dark plant's red flash is on (an incident; the tests switch it).</summary>
        public bool Flashing;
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

        public struct Stats { public int Plants, Poles, Synthesized, Dark, NoRoad, InTunnel, OnRoad, LaneOnly, Skipped, Merged, Stacked; }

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
                else if (plant.Kind == PlantKind.Cycle) Synthesize(plant, roads, inTunnel, ref stats);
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
            stats.Merged += merged;
            output.RemoveAll(pl => pl.Poles.Count == 0);
            return output;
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
