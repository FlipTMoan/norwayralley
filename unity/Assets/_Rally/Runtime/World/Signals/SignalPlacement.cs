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

    /// <summary>One signal plant as the game runs it: poles, stop lines and its cycle.</summary>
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
    /// into two conflict groups by their approach's axis (within 45° of the plant's first pole's axis: group 0); pedestrians
    /// walk with the group parallel to them. A plant without registered points (most municipal plants in Oslo) gets one pole
    /// per road arm found around its centre, on the right of the approaching traffic. Lane signals (1090) are not drawn; points
    /// in a tunnel are skipped. A plant belongs to the tile its centre is in. Pure (tests).
    /// </summary>
    public static class SignalPlacement
    {
        /// <summary>A pole on a flat band moves out to this many metres beyond it.</summary>
        public const double Clear = 0.6;
        /// <summary>Where no spot beyond the shoulders is free: this far outside the carriageway, on the shoulder.</summary>
        public const double ShoulderClear = 0.4;
        /// <summary>Points without a plant within this distance of each other form one plant.</summary>
        public const double OrphanJoin = 40;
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

        public struct Stats { public int Plants, Poles, Synthesized, Dark, NoRoad, InTunnel, OnRoad, LaneOnly, Skipped; }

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
            // points by plant; points without one cluster into plants of their own
            var groups = new SortedDictionary<long, List<SignalPoint>>();
            var orphans = new List<SignalPoint>();
            foreach (var pt in set.Points)
            {
                if (pt.PlantId == 0) { orphans.Add(pt); continue; }
                if (!groups.TryGetValue(pt.PlantId, out var l)) groups[pt.PlantId] = l = new List<SignalPoint>();
                l.Add(pt);
            }
            foreach (var cluster in Cluster(orphans)) groups[-cluster[0].Id] = cluster;
            foreach (var p in set.Plants) if (!groups.ContainsKey(p.Id)) groups[p.Id] = new List<SignalPoint>();
            foreach (var kv in groups)
            {
                plants.TryGetValue(kv.Key, out var info);
                var pts = kv.Value;
                pts.Sort((a, b) => a.Id.CompareTo(b.Id));
                double2 centre;
                if (pts.Count > 0) { centre = double2.zero; foreach (var pt in pts) centre += P(pt.Position); centre /= pts.Count; }
                else if (info != null && info.Geometry.Count > 0) { centre = double2.zero; foreach (var g in info.Geometry) centre += P(g); centre /= info.Geometry.Count; }
                else continue;
                if (!bounds.Contains(new Utm33(centre.x, centre.y))) continue;
                var headKinds = new List<SignalHeadKind>();
                foreach (var pt in pts) foreach (var h in pt.Heads) headKinds.Add(h.Kind);
                var kind = Classify(info?.Use, headKinds);
                if (kind == null) { stats.LaneOnly++; continue; }
                var plant = new TrafficPlant { Id = kv.Key, Kind = kind.Value, Use = info?.Use, Centre = centre, Offset = SignalCycle.Offset(kv.Key) };
                if (pts.Count > 0) PlacePoints(plant, pts, roads, inTunnel, ref stats);
                else if (plant.Kind == PlantKind.Cycle) Synthesize(plant, roads, inTunnel, ref stats);
                if (plant.Poles.Count == 0) { stats.Skipped++; continue; }
                AssignGroups(plant, roads);
                output.Add(plant);
                stats.Plants++;
                if (plant.Kind == PlantKind.Dark) stats.Dark++;
            }
            return output;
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

        static void PlacePoints(TrafficPlant plant, List<SignalPoint> pts, IRoadQuery roads, Func<Utm33, bool> inTunnel, ref Stats stats)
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
                        if (plant.Use == "Gangfelt") heads.Add(new SignalHead { Kind = SignalHeadKind.Pedestrian, Lamps = 2 });
                    }
                }
                var q = P(pt.Position);
                if (inTunnel != null && inTunnel(pt.Position)) { stats.InTunnel++; continue; }
                if (!Seat(ref q, roads, out var hit)) { stats.NoRoad++; continue; }
                if (hit.Distance < 0) { stats.OnRoad++; continue; }
                var pole = MakePole(plant, pt.Id, q, hit, pt.Mount != null && Overhead.Contains(pt.Mount));
                foreach (var h in heads) pole.Heads.Add(new PlacedHead { Kind = h.Kind, Lamps = h.Lamps });
                AddLine(plant, pole, hit);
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

        static void AddLine(TrafficPlant plant, SignalPole pole, RoadHit hit)
        {
            var q = P(pole.Position);
            var d = Approach(q, hit, plant.Centre, plant.Use == "Gangfelt");
            bool stops = false;
            foreach (var h in pole.Heads)
            {
                h.Facing = h.Kind == SignalHeadKind.Pedestrian ? pole.ToRoad : -d;
                if (h.Kind == SignalHeadKind.Main || h.Kind == SignalHeadKind.RedFlash || h.Kind >= SignalHeadKind.ArrowLeft && h.Kind <= SignalHeadKind.ArrowRight) stops = true;
            }
            if (stops) plant.Lines.Add(new StopLine { Point = hit.Point, Dir = d, Half = RoadConstants.FlatHalf(hit.Half) + 0.5f, Group = -1 });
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
        /// Conflict groups: a vehicle head or stop line whose direction lies within 45° of the reference axis (the first stop
        /// line's) is group 0, else 1; a pedestrian head walks with the group parallel to it (it crosses the other).
        /// </summary>
        static void AssignGroups(TrafficPlant plant, IRoadQuery roads)
        {
            if (plant.Lines.Count == 0 && plant.Poles.Count == 0) return;
            double2 axis = plant.Lines.Count > 0 ? plant.Lines[0].Dir : new double2(-plant.Poles[0].ToRoad.y, plant.Poles[0].ToRoad.x);
            for (int i = 0; i < plant.Lines.Count; i++) { var l = plant.Lines[i]; l.Group = AxisGroup(l.Dir, axis); plant.Lines[i] = l; }
            foreach (var pole in plant.Poles)
                foreach (var h in pole.Heads)
                    h.Group = h.Kind == SignalHeadKind.Pedestrian ? 1 - AxisGroup(new double2(-h.Facing.y, h.Facing.x), axis) : AxisGroup(h.Facing, axis);
        }

        public static int AxisGroup(double2 dir, double2 axis) => math.abs(math.dot(math.normalizesafe(dir), math.normalizesafe(axis))) >= 0.7071 ? 0 : 1;

        static double2 P(Utm33 u) => new double2(u.E, u.N);
    }
}
