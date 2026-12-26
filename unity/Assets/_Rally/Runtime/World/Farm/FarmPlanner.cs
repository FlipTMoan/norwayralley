using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>What the farm planner reads of a coarse tile: the map, never what happens to be drawn round the camera, so every player gets the same farms.</summary>
    public interface IFarmMap
    {
        Features Features { get; }
        /// <summary>The mapped ways, tracks, paths and rails (null: none came).</summary>
        RoadGraphData Roads { get; }
        /// <summary>The land-cover class (LandcoverSplat) of the 16 m cell at a point of the tile, and whether trees stand on it.</summary>
        int Cover(double2 p, out bool trees);
        /// <summary>The untouched ground (m a.s.l.; NaN unknown).</summary>
        float Height(double2 p);
        double TreeLine { get; }
    }

    public enum FarmAnimal : byte { Cattle, Horses }

    /// <summary>A fenced pasture beside a farm building: a four-sided piece of land, its corners counter-clockwise, the gate in the side towards the barn.</summary>
    public sealed class Paddock
    {
        public long Id;
        public readonly double2[] Corners = new double2[4];
        public double2 Centre;
        public FarmAnimal Kind;
        /// <summary>Animals of a full herd.</summary>
        public int Count;
        /// <summary>The side (from corner k to k + 1) the gate is in, and where its middle is along it (0..1).</summary>
        public int GateSide; public float GateAt;
        public double2 Barn;
        public float Height;

        /// <summary>Metres inside the fence (negative: outside).</summary>
        public float Inside(double2 p)
        {
            float d = float.MaxValue;
            for (int k = 0; k < 4; k++)
            {
                var a = Corners[k]; var e = Corners[(k + 1) & 3] - a; var q = p - a;
                d = math.min(d, (float)((e.x * q.y - e.y * q.x) / math.length(e)));
            }
            return d;
        }

        /// <summary>The point at (s, t) of the unit square laid over the pasture; inside the fence for 0..1.</summary>
        public double2 At(float s, float t) => math.lerp(math.lerp(Corners[0], Corners[1], s), math.lerp(Corners[3], Corners[2], s), t);
    }

    /// <summary>The farms of one coarse tile.</summary>
    public sealed class FarmTile
    {
        public readonly List<Paddock> Paddocks = new List<Paddock>();
        public readonly List<FarmField> Fields = new List<FarmField>();
        public int Barns;
    }

    /// <summary>
    /// Finds the pastures and the worked fields of a coarse tile (tasks/plan_20261225_farm_life.md). A mask of 8 m squares says where the land is open: OSM
    /// farmland and meadow, or, where a farm building is near, land that no map calls anything else and no forest map has trees on (most Norwegian fields are
    /// not in OSM); clear of roads, tracks, paths, rails, streams, water, houses and their gardens, power poles, sports grounds, steep ground and the tile's edge.
    /// Pastures come first, one beside some of the farms; then fields are grown row by row from seeded points near a road, their rows along the nearest
    /// track, road, stream or field edge. In steps for the streaming budget; the same result for the same map.
    /// </summary>
    public static class FarmPlanner
    {
        public const int N = 256;
        public const float Cell = 8f, Tile = N * Cell;
        /// <summary>A field or pasture is looked for within this many metres of a road cars drive on: it is there to be seen.</summary>
        public const float RoadReach = 210f;
        /// <summary>Unmapped open land counts as farmland within this many metres of a farm building.</summary>
        public const float FarmReach = 650f;
        public const float MaxSlope = 0.2f, MaxPastureSlope = 0.3f;
        /// <summary>Metres from the edge of a road's carriageway to the nearest square a field or pasture may take (a square reaches 5.7 m from its middle).</summary>
        public const float RoadGap = 13f;
        const byte NoField = 1, NoPasture = 2, Used = 4;

        public sealed class Work
        {
            public readonly byte[] Block = new byte[N * N];
            public readonly ushort[] Region = new ushort[N * N];
            /// <summary>Metres to the nearest farm building and drivable road, in 32 m squares.</summary>
            public readonly byte[] NearBarn = new byte[(N / 4) * (N / 4)], NearRoad = new byte[(N / 4) * (N / 4)];
            public readonly byte[] Homes = new byte[(N / 16) * (N / 16)];
            /// <summary>Straight edges the rows can follow (tile metres).</summary>
            public readonly List<float4> Edges = new List<float4>();
            public readonly List<float> Xs = new List<float>();
            public void Clear() { Array.Clear(Block, 0, Block.Length); Array.Clear(Region, 0, Region.Length); Array.Clear(NearBarn, 0, NearBarn.Length); Array.Clear(NearRoad, 0, NearRoad.Length); Array.Clear(Homes, 0, Homes.Length); Edges.Clear(); }
        }

        static readonly HashSet<string> AnimalTags = new HashSet<string> { "barn", "cowshed", "stable", "farm_auxiliary" };

        /// <summary>A building of a farm's yard: the register's 241 (house for animals, fodder and the crop) or 249 (other farm building), or OSM's barn, cowshed or stable without a code.</summary>
        public static bool IsFarmBuilding(Building b, out bool animals)
        {
            int code = BuildingType.Of(b.Tags).Code;
            bool tag = b.Tags.TryGetValue("building", out var t) && AnimalTags.Contains(t);
            animals = code == 241 || code == 0 && tag && t != "farm_auxiliary";
            return animals || code == 249 || code == 0 && tag;
        }

        static float HalfWidth(string kind)
        {
            switch (kind)
            {
                case "motorway": case "motorway_link": return 12f;
                case "trunk": case "primary": return 6.5f;
                case "secondary": case "trunk_link": case "primary_link": return 5.5f;
                case "track": case "path": return 2f;
                case "service": return 3f;
                default: return 4.5f;
            }
        }

        /// <summary>The whole tile at once (tests, surveys).</summary>
        public static FarmTile Plan(IFarmMap map, double2 origin, Work w = null)
        {
            var o = new FarmTile(); var e = Steps(map, origin, w ?? new Work(), o);
            while (e.MoveNext()) { }
            return o;
        }

        public static IEnumerator Steps(IFarmMap map, double2 origin, Work w, FarmTile output)
        {
            w.Clear();
            var f = map.Features;
            if (f == null) yield break;
            // Farm buildings and homes first: a tile without a farm has no farm life.
            var barns = new List<(Building b, double2 at, float area, bool animals)>();
            int budget = 0;
            foreach (var b in f.Buildings)
            {
                if (b.Polygon.Count < 3) continue;
                bool farm = IsFarmBuilding(b, out bool animals);
                var (c, area) = Middle(b.Polygon);
                if (farm && area >= 60f)
                {
                    Near(w.NearBarn, c - origin, FarmReach);
                    if (Within(c - origin)) barns.Add((b, c, area, animals));
                }
                else if (area > 45f) { var q = (int2)math.floor((c - origin) / (Cell * 16)); if (q.x >= 0 && q.y >= 0 && q.x < N / 16 && q.y < N / 16) { int k = q.y * (N / 16) + q.x; if (w.Homes[k] < 255) w.Homes[k]++; } }
                if (area > 200f) Fill(w, b.Polygon, origin, NoField | NoPasture, 0);   // a greenhouse is wider than its walls' margins
                float r = farm ? 9f : area > 45f ? 24f : 12f;
                float g = farm ? 5f : area > 45f ? 20f : 9f;
                if (area > 200f) { MarkBuilding(w, b.Polygon, origin, r, NoField); MarkBuilding(w, b.Polygon, origin, g, NoPasture); }
                else   // a house: a circle round it (a town tile has thousands)
                {
                    double far = 0; foreach (var p in b.Polygon) far = math.max(far, math.distance(P(p), c));
                    var at = (float2)(c - origin); Mark(w.Block, at, at, r + (float)far, NoField); Mark(w.Block, at, at, g + (float)far, NoPasture);
                }
                if ((++budget & 7) == 0) yield return null;
            }
            output.Barns = barns.Count;
            bool any = false; foreach (var n in w.NearBarn) if (n != 0) { any = true; break; }
            if (!any) yield break;
            yield return null;
            // Lines nobody ploughs over.
            const byte Both = NoField | NoPasture;
            if (map.Roads != null)
            {
                foreach (var way in map.Roads.Ways)
                {
                    string kind = way.Kind; float half = HalfWidth(kind);
                    bool drive = kind != "track" && kind != "path";
                    if (Line(w, way.Nodes, origin, half + (drive ? RoadGap : 9f), Both, true) && drive) for (int k = 0; k + 1 < way.Nodes.Count; k++) NearLine(w.NearRoad, P(way.Nodes[k]) - origin, P(way.Nodes[k + 1]) - origin, RoadReach);
                    if ((++budget & 3) == 0) yield return null;
                }
                foreach (var way in map.Roads.Paths) Line(w, way.Nodes, origin, 9f, Both, true);
                foreach (var way in map.Roads.Rails) Line(w, way.Nodes, origin, 14f, Both, true);
                foreach (var a in map.Roads.Areas) { Fill(w, a.Outer, origin, Both, 0); Line(w, a.Outer, origin, 8f, Both, false); }
            }
            yield return null;
            foreach (var way in f.Waterways) if (!way.Culvert) Line(w, way.Points, origin, 9f + way.Width * 0.5f, Both, true);
            foreach (var way in f.Fences) Line(w, way.Points, origin, 7f, Both, true);
            foreach (var line in f.PowerLines) Poles(w, line, origin, Both);
            for (int rw = 0; rw < AirportTraffic.RunwayCount; rw++) { AirportTraffic.RunwayEnds(rw, out var a, out var b); Mark(w.Block, (float2)(P(a) - origin), (float2)(P(b) - origin), 400f, Both); }
            foreach (var s in f.Sports) { Fill(w, s.Outer, origin, Both, 0); Line(w, s.Outer, origin, 9f, Both, false); }
            foreach (var s in f.Sights) foreach (var p in s.Points) Mark(w.Block, (float2)(P(p) - origin), (float2)(P(p) - origin), 14f, Both);
            yield return null;
            // Areas: a field has its own number, everything else the map names is not a field.
            for (int k = 0; k < f.Areas.Count; k++)
            {
                var a = f.Areas[k];
                if (a.Rings.Count == 0 || a.Rings[0].Count < 3) continue;
                if (a.Kind == "farmland" || a.Kind == "meadow")
                {
                    Fill(w, a.Rings[0], origin, 0, (ushort)(2 + k % 60000));
                    for (int h = 1; h < a.Rings.Count; h++) Fill(w, a.Rings[h], origin, Both, 0);
                    foreach (var ring in a.Rings) Line(w, ring, origin, 6f, Both, true);
                }
                if ((k & 3) == 3) yield return null;
            }
            foreach (var a in f.Areas)
                if (a.Kind != "farmland" && a.Kind != "meadow")
                {
                    if (a.Rings.Count == 0 || a.Rings[0].Count < 3) continue;
                    bool wet = a.Kind == "water" || a.Kind == "wetland";
                    Fill(w, a.Rings[0], origin, Both, 0);
                    Line(w, a.Rings[0], origin, wet ? 10f : 6f, Both, false);
                    if ((++budget & 3) == 0) yield return null;
                }
            yield return null;
            // The land itself, two squares at a time (the forest map's 16 m).
            for (int j = 0; j < N; j += 2)
            {
                for (int i = 0; i < N; i += 2)
                {
                    if (w.NearRoad[(j / 4) * (N / 4) + i / 4] == 0 || (w.Block[j * N + i] & w.Block[j * N + i + 1] & w.Block[(j + 1) * N + i] & w.Block[(j + 1) * N + i + 1] & Both) == Both) { Close(w, i, j, Both); continue; }
                    var p = origin + new double2(i + 1, j + 1) * Cell;
                    int cls = map.Cover(p, out bool trees);
                    if (trees)   // their crowns reach out of the square: a balk of 8 m
                        for (int y = math.max(0, j - 1); y <= math.min(N - 1, j + 2); y++) for (int x = math.max(0, i - 1); x <= math.min(N - 1, i + 2); x++) w.Block[y * N + x] |= NoField;
                    if (trees || cls != LandcoverSplat.Open && cls != LandcoverSplat.Field && cls != LandcoverSplat.Pasture) { Close(w, i, j, Both); continue; }
                    if (w.Region[j * N + i] == 0 && (w.NearBarn[(j / 4) * (N / 4) + i / 4] == 0 || HomesNear(w, i, j) > 24)) { Close(w, i, j, Both); continue; }
                    float h = map.Height(p), hx = map.Height(p + new double2(12, 0)) - map.Height(p - new double2(12, 0)), hy = map.Height(p + new double2(0, 12)) - map.Height(p - new double2(0, 12));
                    float slope = math.sqrt(hx * hx + hy * hy) / 24f;
                    if (!(h > 0.8f) || !(slope < MaxPastureSlope) || h > map.TreeLine - 60) { Close(w, i, j, Both); continue; }
                    if (slope > MaxSlope) Close(w, i, j, NoField);
                }
                if ((j & 3) == 2) yield return null;
            }
            for (int k = 0; k < N; k++) { w.Block[k] |= Both; w.Block[(N - 1) * N + k] |= Both; w.Block[k * N] |= Both; w.Block[k * N + N - 1] |= Both; }

            // Pastures: the biggest animal house of a yard speaks for the farm.
            barns.Sort((a, b) => a.area != b.area ? b.area.CompareTo(a.area) : a.b.Id.CompareTo(b.b.Id));
            var yards = new List<double2>();
            foreach (var b in barns)
            {
                if (!b.animals || b.area < 90f) continue;
                bool known = false; foreach (var y in yards) known |= math.distance(y, b.at) < 160.0;
                if (known) continue;
                yards.Add(b.at);
                var pd = PlacePaddock(w, map, origin, b.at, b.b);
                if (pd != null) output.Paddocks.Add(pd);
                yield return null;
            }
            // Fields, from seeded points in a seeded order.
            var seeds = new List<(uint order, float2 p)>();
            const float Step = 96f;
            for (int j = 0; j < (int)(Tile / Step); j++)
                for (int i = 0; i < (int)(Tile / Step); i++)
                {
                    long id = FarmRules.IdAt(origin + new double2(i, j) * Step);
                    var p = (new float2(i, j) + 0.15f + 0.7f * new float2(FarmRules.Rand(id, 31), FarmRules.Rand(id, 32))) * Step;
                    if (Free(w, p, NoField, out _)) seeds.Add(((uint)(FarmRules.Rand(id, 33) * 4e9f), p));
                }
            seeds.Sort((a, b) => a.order.CompareTo(b.order));
            foreach (var s in seeds)
            {
                if (!Free(w, s.p, NoField, out ushort region)) continue;
                var field = Grow(w, origin, s.p, region);
                if (field != null)
                {
                    field.Height = map.Height(field.Origin);
                    var ll = Proj.ToLatLon(new Utm33(field.Origin.x, field.Origin.y));
                    field.Crop = FarmRules.CropOf(field.Id, ll.Lat, ll.Lon, field.Height);
                    output.Fields.Add(field);
                }
                yield return null;
            }
        }

        // ---- the mask -------------------------------------------------------------------------------------------------

        static double2 P(Utm33 p) => new double2(p.E, p.N);
        static bool Within(double2 q) => q.x > 0 && q.y > 0 && q.x < Tile && q.y < Tile;
        static void Close(Work w, int i, int j, byte bits) { w.Block[j * N + i] |= bits; w.Block[j * N + i + 1] |= bits; w.Block[(j + 1) * N + i] |= bits; w.Block[(j + 1) * N + i + 1] |= bits; }
        static int HomesNear(Work w, int i, int j)
        {
            int n = 0, a = i / 16, b = j / 16;
            for (int y = math.max(0, b - 1); y <= math.min(N / 16 - 1, b + 1); y++) for (int x = math.max(0, a - 1); x <= math.min(N / 16 - 1, a + 1); x++) n += w.Homes[y * (N / 16) + x];
            return n;
        }

        static bool Free(Work w, float2 p, byte bit, out ushort region)
        {
            int i = (int)math.floor(p.x / Cell), j = (int)math.floor(p.y / Cell); region = 0;
            if (i < 0 || j < 0 || i >= N || j >= N) return false;
            region = w.Region[j * N + i];
            return (w.Block[j * N + i] & (bit | Used)) == 0;
        }

        /// <summary>Marks the squares whose middle is within <paramref name="r"/> m of a line.</summary>
        static bool Mark(byte[] grid, float2 a, float2 b, float r, byte bits)
        {
            float2 lo = math.min(a, b) - r, hi = math.max(a, b) + r;
            if (hi.x < 0 || hi.y < 0 || lo.x > Tile || lo.y > Tile) return false;
            int i0 = math.max(0, (int)(lo.x / Cell)), i1 = math.min(N - 1, (int)(hi.x / Cell)), j0 = math.max(0, (int)(lo.y / Cell)), j1 = math.min(N - 1, (int)(hi.y / Cell));
            float2 ab = b - a; float l2 = math.max(1e-6f, math.lengthsq(ab)), r2 = r * r;
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var p = new float2(i + 0.5f, j + 0.5f) * Cell;
                    if (math.distancesq(p, a + ab * math.saturate(math.dot(p - a, ab) / l2)) <= r2) grid[j * N + i] |= bits;
                }
            return true;
        }

        static bool Line(Work w, List<Utm33> pts, double2 origin, float r, byte bits, bool edge)
        {
            bool any = false;
            for (int k = 0; k + 1 < pts.Count; k++)
            {
                var a = (float2)(P(pts[k]) - origin); var b = (float2)(P(pts[k + 1]) - origin);
                if (!Mark(w.Block, a, b, r, bits)) continue;
                any = true;
                if (edge && math.distancesq(a, b) > 30f * 30f) w.Edges.Add(new float4(a, b));
            }
            return any;
        }

        static void MarkBuilding(Work w, List<Utm33> ring, double2 origin, float r, byte bits)
        {
            for (int k = 0; k < ring.Count; k++) Mark(w.Block, (float2)(P(ring[k]) - origin), (float2)(P(ring[(k + 1) % ring.Count]) - origin), r, bits);
        }

        static void Poles(Work w, PowerLine line, double2 origin, byte bits)
        {
            bool big = SceneryRules.IsTransmission(line.Kind);
            for (int k = 0; k + 1 < line.Points.Count; k++)
            {
                var a = (float2)(P(line.Points[k]) - origin); var b = (float2)(P(line.Points[k + 1]) - origin);
                int n = SceneryRules.Spans(math.distance(a, b), big);
                for (int s = 0; s <= n; s++) { var p = math.lerp(a, b, s / (float)n); Mark(w.Block, p, p, big ? 16f : 7f, bits); }
            }
        }

        static void Near(byte[] grid, double2 q, float r) => NearLine(grid, q, q, r);
        static void NearLine(byte[] grid, double2 a, double2 b, float r)
        {
            const float C = Cell * 4; const int M = N / 4;
            float2 fa = (float2)a, fb = (float2)b, lo = math.min(fa, fb) - r, hi = math.max(fa, fb) + r;
            if (hi.x < 0 || hi.y < 0 || lo.x > Tile || lo.y > Tile) return;
            float2 ab = fb - fa; float l2 = math.max(1e-6f, math.lengthsq(ab));
            for (int j = math.max(0, (int)(lo.y / C)); j <= math.min(M - 1, (int)(hi.y / C)); j++)
                for (int i = math.max(0, (int)(lo.x / C)); i <= math.min(M - 1, (int)(hi.x / C)); i++)
                {
                    if (grid[j * M + i] != 0) continue;
                    var p = new float2(i + 0.5f, j + 0.5f) * C;
                    if (math.distancesq(p, fa + ab * math.saturate(math.dot(p - fa, ab) / l2)) <= r * r) grid[j * M + i] = 1;
                }
        }

        /// <summary>The squares whose middle lies in a ring: closed (<paramref name="bits"/>) or given a field's number.</summary>
        static void Fill(Work w, List<Utm33> ring, double2 origin, byte bits, ushort region)
        {
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var p in ring) { lo = math.min(lo, p.N); hi = math.max(hi, p.N); }
            int j0 = math.max(0, (int)math.floor((lo - origin.y) / Cell)), j1 = math.min(N - 1, (int)math.floor((hi - origin.y) / Cell));
            for (int j = j0; j <= j1; j++)
            {
                double y = origin.y + (j + 0.5) * Cell;
                w.Xs.Clear();
                for (int a = 0, b = ring.Count - 1; a < ring.Count; b = a++)
                    if ((ring[a].N > y) != (ring[b].N > y)) w.Xs.Add((float)((ring[b].E - ring[a].E) * (y - ring[a].N) / (ring[b].N - ring[a].N) + ring[a].E - origin.x));
                w.Xs.Sort();
                for (int k = 0; k + 1 < w.Xs.Count; k += 2)
                    for (int i = math.max(0, (int)math.ceil(w.Xs[k] / Cell - 0.5f)); i <= math.min(N - 1, (int)math.floor(w.Xs[k + 1] / Cell - 0.5f)); i++)
                    { w.Block[j * N + i] |= bits; w.Region[j * N + i] = region; }
            }
        }

        static (double2 c, float area) Middle(List<Utm33> ring)
        {
            var o = P(ring[0]); double a = 0; double2 c = 0;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                double2 p = P(ring[j]) - o, q = P(ring[i]) - o; double x = p.x * q.y - q.x * p.y;
                a += x; c += (p + q) * x;
            }
            return math.abs(a) < 1e-3 ? (o, 0f) : (o + c / (3 * a), (float)math.abs(a / 2));
        }

        // ---- pastures -------------------------------------------------------------------------------------------------

        /// <summary>The share of farms with animals outside: fewer in the grain districts, where most yards have none left.</summary>
        public static float PastureShare(float grain) => math.lerp(0.62f, 0.3f, math.saturate(grain / 0.7f));

        static Paddock PlacePaddock(Work w, IFarmMap map, double2 origin, double2 barn, Building b)
        {
            long id = FarmRules.IdAt(barn);
            var ll = Proj.ToLatLon(new Utm33(barn.x, barn.y));
            float grain = FarmRules.GrainShare(ll.Lat, ll.Lon, map.Height(barn));
            if (FarmRules.Rand(id, 41) > PastureShare(grain)) return null;
            bool stable = b.Tags.TryGetValue("building", out var tag) && tag == "stable";
            bool horses = stable || FarmRules.Rand(id, 42) < math.lerp(0.2f, 0.5f, grain / 0.7f);
            var at = (float2)(barn - origin);
            // The barn's long wall, and the nearest road or edge: a pasture lies along one of them.
            float2 wall = new float2(1, 0); float longest = 0;
            for (int k = 0; k < b.Polygon.Count; k++) { var e = (float2)(P(b.Polygon[(k + 1) % b.Polygon.Count]) - P(b.Polygon[k])); if (math.lengthsq(e) > longest) { longest = math.lengthsq(e); wall = math.normalize(e); } }
            var along = EdgeNear(w, at, 160f, wall);
            Paddock best = null; float bestScore = float.MaxValue;
            for (int size = 0; size < 3 && best == null; size++)
            {
                float2 half = horses ? new float2(30f - 6f * size, 20f - 3f * size) : new float2(44f - 9f * size, 29f - 4.5f * size);
                for (int turn = 0; turn < 4; turn++)
                {
                    float2 u = turn < 2 ? along : wall; if (turn % 2 == 1) u = new float2(-u.y, u.x);
                    var v = new float2(-u.y, u.x);
                    for (int ring = 0; ring < 5; ring++)
                        for (int k = 0; k < 12; k++)
                        {
                            float ang = (k + 0.5f * (ring % 2)) * math.PI / 6f;
                            var c = at + new float2(math.cos(ang), math.sin(ang)) * (half.y + 14f + ring * 14f);
                            float score = ring * 14f + 12f * FarmRules.Rand(id, 50 + ring * 48 + k * 4 + turn);
                            if (score >= bestScore || !RectFree(w, c, u, v, half)) continue;
                            bestScore = score;
                            best = new Paddock { Id = id, Centre = origin + (double2)c, Kind = horses ? FarmAnimal.Horses : FarmAnimal.Cattle, Barn = barn };
                            for (int q = 0; q < 4; q++)
                            {
                                // Drawn in a little here and there: no farmer fences with a set square.
                                float2 s = new float2(q == 0 || q == 3 ? -1 : 1, q < 2 ? -1 : 1) * half * (1f - 0.14f * new float2(FarmRules.Rand(id, 60 + q), FarmRules.Rand(id, 64 + q)));
                                best.Corners[q] = origin + (double2)(c + u * s.x + v * s.y);
                            }
                        }
                }
            }
            if (best == null) return null;
            float near = float.MaxValue;
            for (int k = 0; k < 4; k++) { float d = (float)math.distance((best.Corners[k] + best.Corners[(k + 1) & 3]) * 0.5, barn); if (d < near) { near = d; best.GateSide = k; } }
            best.GateAt = 0.25f + 0.5f * FarmRules.Rand(id, 43);
            float area = 0f; for (int k = 0; k < 4; k++) { var p = best.Corners[k] - best.Centre; var q = best.Corners[(k + 1) & 3] - best.Centre; area += (float)(p.x * q.y - q.x * p.y) * 0.5f; }
            best.Count = horses ? 1 + (int)(FarmRules.Rand(id, 44) * math.min(4f, area / 450f)) : math.clamp((int)(area / 420f * (0.6f + 0.7f * FarmRules.Rand(id, 44))), 3, 11);
            best.Height = map.Height(best.Centre);
            // Its land is taken, and a strip round the fence.
            MarkPaddock(w, best, origin);
            return best;
        }

        static void MarkPaddock(Work w, Paddock p, double2 origin)
        {
            var c = (float2)(p.Centre - origin); float r = 0; for (int k = 0; k < 4; k++) r = math.max(r, (float)math.distance(p.Corners[k], p.Centre));
            r += 10f;
            for (int j = math.max(0, (int)((c.y - r) / Cell)); j <= math.min(N - 1, (int)((c.y + r) / Cell)); j++)
                for (int i = math.max(0, (int)((c.x - r) / Cell)); i <= math.min(N - 1, (int)((c.x + r) / Cell)); i++)
                    if (p.Inside(origin + new double2(i + 0.5, j + 0.5) * Cell) > -10f) w.Block[j * N + i] |= Used;
        }

        static bool RectFree(Work w, float2 c, float2 u, float2 v, float2 half)
        {
            int region = -1;
            for (float a = -half.x; ; a = math.min(a + 7f, half.x))
            {
                for (float b = -half.y; ; b = math.min(b + 7f, half.y))
                {
                    if (!Free(w, c + u * a + v * b, NoPasture, out ushort r)) return false;
                    if (region < 0) region = r; else if (region != r) return false;
                    if (b >= half.y) break;
                }
                if (a >= half.x) break;
            }
            return true;
        }

        /// <summary>The direction of the edge nearest to a point.</summary>
        static float2 EdgeNear(Work w, float2 p, float reach, float2 none)
        {
            float best = reach; var dir = none;
            foreach (var e in w.Edges)
            {
                float2 ab = e.zw - e.xy; float len = math.length(ab);
                float d = math.distance(p, e.xy + ab * math.saturate(math.dot(p - e.xy, ab) / (len * len))) - math.min(len, 150f) * 0.25f;   // a long edge counts from further away
                if (d < best) { best = d; dir = ab / len; }
            }
            return dir;
        }

        // ---- fields ---------------------------------------------------------------------------------------------------

        public const float MaxHalfLength = 160f, MaxHalfWidth = 105f, MinWidth = 44f, MinLength = 68f, MinArea = 6000f;

        /// <summary>A field's end is straight where that costs little land: of the lines inside the rows' ends the one that leaves most.</summary>
        static void Straighten(float2[] ends)
        {
            int n = ends.Length; float area = 0; foreach (var e in ends) area += e.y - e.x;
            float2 a = 0, b = 0, best = float.MinValue;
            for (int k = -12; k <= 12; k++)
            {
                float lean = k * 0.05f * 5f; float2 q = new float2(float.MinValue, float.MaxValue);
                for (int i = 0; i < n; i++) q = new float2(math.max(q.x, ends[i].x - lean * i), math.min(q.y, ends[i].y - lean * i));
                float2 mid = q + lean * (n - 1) * 0.5f;   // the line's middle: as far out as it can be
                if (-mid.x > best.x) { best.x = -mid.x; a.x = q.x; b.x = lean; }
                if (mid.y > best.y) { best.y = mid.y; a.y = q.y; b.y = lean; }
            }
            if ((best.x + best.y) * n < 0.7f * area) return;
            for (int i = 0; i < n; i++) ends[i] = a + b * i;
        }

        /// <summary>Grows a field from a point: row beside row as far as the land is free and the same, then trims its ends so that no edge is steeper than the rows can follow. Null: too small.</summary>
        static FarmField Grow(Work w, double2 origin, float2 seed, ushort region)
        {
            var u = EdgeNear(w, seed, 240f, new float2(1, 0)); var v = new float2(-u.y, u.x);
            const float Dv = 5f, Du = 4f;
            int m = (int)(MaxHalfWidth / Dv);
            var ends = new float2[2 * m + 1];
            bool Row(float y, float from, out float2 e)
            {
                e = default;
                var c = seed + v * y;
                bool Ok(float x) => Free(w, c + u * x, NoField, out ushort r) && r == region;
                if (!Ok(from)) return false;
                float a = from, b = from;
                while (a - Du > -MaxHalfLength && Ok(a - Du)) a -= Du;
                while (b + Du < MaxHalfLength && Ok(b + Du)) b += Du;
                e = new float2(a, b);
                return b - a >= MinLength * 0.75f;
            }
            if (!Row(0f, 0f, out ends[m])) return null;
            int lo = m, hi = m;
            while (hi < 2 * m && Row((hi + 1 - m) * Dv, (ends[hi].x + ends[hi].y) * 0.5f, out ends[hi + 1])) hi++;
            while (lo > 0 && Row((lo - 1 - m) * Dv, (ends[lo].x + ends[lo].y) * 0.5f, out ends[lo - 1])) lo--;
            int n = hi - lo + 1;
            // Calm edges: the squares' steps averaged, never outside them, then drawn in where they jump.
            var calm = new float2[n];
            for (int i = 0; i < n; i++)
            {
                float2 s = 0; int k = 0;
                for (int d = -4; d <= 4; d++) if (i + d >= 0 && i + d < n) { s += ends[lo + i + d]; k++; }
                s /= k;
                calm[i] = new float2(math.max(s.x, ends[lo + i].x), math.min(s.y, ends[lo + i].y));
            }
            const float Lean = 0.7f * Dv;
            for (int i = 1; i < n; i++) calm[i] = new float2(math.max(calm[i].x, calm[i - 1].x - Lean), math.min(calm[i].y, calm[i - 1].y + Lean));
            for (int i = n - 2; i >= 0; i--) calm[i] = new float2(math.max(calm[i].x, calm[i + 1].x - Lean), math.min(calm[i].y, calm[i + 1].y + Lean));
            Straighten(calm);
            int first = 0, last = n - 1;
            while (first < last && calm[first].y - calm[first].x < MinLength) first++;
            while (last > first && calm[last].y - calm[last].x < MinLength) last--;
            for (int i = first; i <= last; i++) if (calm[i].y - calm[i].x < MinLength) return null;
            if ((last - first) * Dv < MinWidth) return null;
            var f = new FarmField { U = u, V = v, VStep = (last - first) * Dv / (FarmField.Rows - 1), Id = 0 };
            float midU = 0, midV = (lo - m + (first + last) * 0.5f) * Dv;
            for (int i = first; i <= last; i++) midU += (calm[i].x + calm[i].y) * 0.5f / (last - first + 1);
            f.Origin = origin + (double2)(seed + u * midU + v * midV);
            f.VMin = -(last - first) * 0.5f * Dv;
            for (int r = 0; r < FarmField.Rows; r++)
            {
                float x = first + (last - first) * r / (float)(FarmField.Rows - 1); int i = math.min((int)x, last - 1);
                f.Ends[r] = math.lerp(calm[i], calm[i + 1], x - i) - midU;
            }
            if (f.AreaM2 < MinArea) return null;
            f.Id = FarmRules.IdAt(f.Origin);
            // Taken, with a green balk round it.
            float reach = f.Reach + 10f; var c0 = (float2)(f.Origin - origin);
            for (int j = math.max(0, (int)((c0.y - reach) / Cell)); j <= math.min(N - 1, (int)((c0.y + reach) / Cell)); j++)
                for (int i = math.max(0, (int)((c0.x - reach) / Cell)); i <= math.min(N - 1, (int)((c0.x + reach) / Cell)); i++)
                    if (f.Inside(origin + new double2(i + 0.5, j + 0.5) * Cell) > -9f) w.Block[j * N + i] |= Used;
            return f;
        }
    }
}
