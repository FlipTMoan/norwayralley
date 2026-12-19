using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.Geo
{
    /// <summary>
    /// One NVDB road polyline of the surface answer (NvdbSource.FetchSurfaces): a Vegdekke (type 241) with its surface (roads.js
    /// <c>fetchRoadSurfaces</c> entries), or, with <see cref="Width"/> &gt; 0, a Vegbredde (838 computed, 583 historic) with its paved width.
    /// </summary>
    public sealed class RoadSurfaceLine
    {
        public Surface Kind;                       // Asphalt or Gravel (a surface line)
        /// <summary>Paved width in metres; 0 on a surface line.</summary>
        public float Width;
        /// <summary>The NVDB type a width came from (838 or 583).</summary>
        public int WidthType;
        /// <summary>A width placed on a road whose carriageways are not separate in NVDB: both directions' width.</summary>
        public bool BothWays;
        public List<Utm33> Points = new List<Utm33>();
        public bool IsWidth => Width > 0;
        /// <summary>
        /// A central barrier (NVDB 5 Rekkverk, Bruksområde Midtdeler; 2026-12-15) instead of a surface: <see cref="RailSteel"/> or
        /// <see cref="RailConcrete"/>; <see cref="RailsKnown"/> on a line without points says the answer holds the box's barriers (none
        /// may be there); 0 on surface and width lines.
        /// </summary>
        public int Rail;
        public const int RailsKnown = -1, RailSteel = 1, RailConcrete = 2;
    }

    /// <summary>
    /// The registered widths (<see cref="RoadSurfaceLine.Width"/>) in 64 m buckets: a road point takes the width of the nearest width
    /// polyline within <see cref="MaxDist"/> that runs along it (within <see cref="MaxTurnDeg"/>°: at a junction the crossing road's
    /// width is nearer than the road's own), 838 (computed) before 583 (historic) where both are near.
    /// </summary>
    public sealed class RoadWidthIndex
    {
        public const double Cell = 64;
        public const double MaxDist = 12;
        public const double MaxTurnDeg = 30;
        static readonly double MinCos = math.cos(math.radians(MaxTurnDeg));

        struct Seg { public double2 A, B; public RoadSurfaceLine Line; }
        readonly Dictionary<long, List<Seg>> buckets = new Dictionary<long, List<Seg>>(LongKeys.Comparer);
        public int Count { get; private set; }

        static long Key(int bx, int bz) => ((long)bx << 32) ^ (uint)bz;

        public RoadWidthIndex(IReadOnlyList<RoadSurfaceLine> lines)
        {
            if (lines == null) return;
            foreach (var line in lines)
            {
                if (!line.IsWidth) continue;
                Count++;
                for (int i = 0; i + 1 < line.Points.Count; i++)
                {
                    var s = new Seg { A = new double2(line.Points[i].E, line.Points[i].N), B = new double2(line.Points[i + 1].E, line.Points[i + 1].N), Line = line };
                    if (math.distancesq(s.A, s.B) < 1e-6) continue;
                    int bx0 = (int)math.floor(math.min(s.A.x, s.B.x) / Cell), bx1 = (int)math.floor(math.max(s.A.x, s.B.x) / Cell);
                    int bz0 = (int)math.floor(math.min(s.A.y, s.B.y) / Cell), bz1 = (int)math.floor(math.max(s.A.y, s.B.y) / Cell);
                    for (int bz = bz0; bz <= bz1; bz++)
                        for (int bx = bx0; bx <= bx1; bx++)
                        {
                            if (!buckets.TryGetValue(Key(bx, bz), out var list)) buckets[Key(bx, bz)] = list = new List<Seg>();
                            list.Add(s);
                        }
                }
            }
        }

        /// <summary>The width line nearest to <paramref name="p"/> running along <paramref name="dir"/> (unit) within <paramref name="maxDist"/>,
        /// a 838 line before a 583 one; null when none. <paramref name="distance"/>: how far its line is from the point.</summary>
        public RoadSurfaceLine Nearest(double2 p, double2 dir, out double distance, double maxDist = MaxDist) => Nearest(p, dir, out distance, out _, maxDist);

        /// <summary><see cref="Nearest(double2, double2, out double, double)"/> with the direction of the line's segment there (<paramref name="along"/>, as the line runs).</summary>
        public RoadSurfaceLine Nearest(double2 p, double2 dir, out double distance, out double2 along, double maxDist = MaxDist)
        {
            along = double2.zero;
            int bx = (int)math.floor(p.x / Cell), bz = (int)math.floor(p.y / Cell), r = (int)math.ceil(maxDist / Cell);
            RoadSurfaceLine best = null; double bestD = maxDist; bool bestComputed = false;
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    if (!buckets.TryGetValue(Key(bx + di, bz + dj), out var list)) continue;
                    foreach (var s in list)
                    {
                        double2 ab = s.B - s.A;
                        double l2 = math.lengthsq(ab);
                        if (math.abs(math.dot(ab, dir)) < MinCos * math.sqrt(l2)) continue;
                        double t = math.clamp(math.dot(p - s.A, ab) / l2, 0, 1);
                        double d = math.distance(p, s.A + ab * t);
                        bool computed = s.Line.WidthType != 583;
                        if (d >= maxDist) continue;
                        if (best == null || computed && !bestComputed || computed == bestComputed && d < bestD) { bestD = d; best = s.Line; bestComputed = computed; along = ab; }
                    }
                }
            distance = best != null ? bestD : double.PositiveInfinity;
            return best;
        }
    }

    /// <summary>
    /// roads.js <c>assignSurfaces</c>: registered surface polylines in 64 m buckets; a point takes the kind of the
    /// nearest polyline strictly within <c>maxDist</c> (12 m by default), else nothing (the caller's OSM fallback).
    /// </summary>
    public sealed class RoadSurfaceIndex
    {
        public const double Cell = 64;
        public const double DefaultMaxDist = 12;
        /// <summary>A polyline segment counts for a way only within about 45° of its direction (<see cref="Nearest(double2, double2, double)"/>).</summary>
        public const double AlongCos = 0.7;

        struct Seg { public double2 A, B; public Surface Kind; }
        readonly Dictionary<long, List<Seg>> buckets = new Dictionary<long, List<Seg>>(LongKeys.Comparer);

        static long Key(int bx, int bz) => ((long)bx << 32) ^ (uint)bz;

        public RoadSurfaceIndex(IReadOnlyList<RoadSurfaceLine> lines)
        {
            if (lines == null) return;
            foreach (var line in lines)
                for (int i = 0; i + 1 < line.Points.Count && !line.IsWidth && line.Rail == 0; i++)
                {
                    var s = new Seg { A = new double2(line.Points[i].E, line.Points[i].N), B = new double2(line.Points[i + 1].E, line.Points[i + 1].N), Kind = line.Kind };
                    int bx0 = (int)math.floor(math.min(s.A.x, s.B.x) / Cell), bx1 = (int)math.floor(math.max(s.A.x, s.B.x) / Cell);
                    int bz0 = (int)math.floor(math.min(s.A.y, s.B.y) / Cell), bz1 = (int)math.floor(math.max(s.A.y, s.B.y) / Cell);
                    for (int bz = bz0; bz <= bz1; bz++)
                        for (int bx = bx0; bx <= bx1; bx++)
                        {
                            if (!buckets.TryGetValue(Key(bx, bz), out var list)) buckets[Key(bx, bz)] = list = new List<Seg>();
                            list.Add(s);
                        }
                }
        }

        /// <summary>The kind of the nearest registered polyline closer than <paramref name="maxDist"/>, or null.</summary>
        public Surface? Nearest(double2 p, double maxDist = DefaultMaxDist) => Nearest(p, double2.zero, maxDist);

        /// <summary>
        /// As above, counting only polylines running along <paramref name="dir"/> (a unit direction; zero: any). A side road's line
        /// crossing a way near a junction is not the way's surface (owner 2026-12-16, asphalt continuous): without this a paved road took
        /// a crossing gravel road's material for a few samples, and a track the main road's.
        /// </summary>
        public Surface? Nearest(double2 p, double2 dir, double maxDist = DefaultMaxDist)
        {
            bool along = math.lengthsq(dir) > 0;
            int bx = (int)math.floor(p.x / Cell), bz = (int)math.floor(p.y / Cell), r = (int)math.ceil(maxDist / Cell);
            Surface? best = null; double bestD = maxDist;
            for (int dj = -r; dj <= r; dj++)
                for (int di = -r; di <= r; di++)
                {
                    if (!buckets.TryGetValue(Key(bx + di, bz + dj), out var list)) continue;
                    foreach (var s in list)
                    {
                        double2 ab = s.B - s.A;
                        double l2 = math.lengthsq(ab); if (l2 == 0) l2 = 1;
                        if (along && math.abs(math.dot(ab, dir)) < AlongCos * math.sqrt(l2)) continue;
                        double t = math.clamp(math.dot(p - s.A, ab) / l2, 0, 1);
                        double d = math.distance(p, s.A + ab * t);
                        if (d < bestD) { bestD = d; best = s.Kind; }
                    }
                }
            return best;
        }

        /// <summary>
        /// assignSurfaces over a list of points: <paramref name="result"/>[i] gets the measured kind where a polyline is
        /// near and is left as it was elsewhere (pre-fill it with the fallback, or null to see what was measured).
        /// Returns how many points got a measured surface.
        /// </summary>
        public static int Assign(IReadOnlyList<double2> points, IReadOnlyList<RoadSurfaceLine> lines, Surface?[] result, double maxDist = DefaultMaxDist)
        {
            var index = new RoadSurfaceIndex(lines);
            int measured = 0;
            for (int i = 0; i < points.Count; i++)
            {
                var k = index.Nearest(points[i], maxDist);
                if (k.HasValue) { result[i] = k; measured++; }
            }
            return measured;
        }
    }
}
