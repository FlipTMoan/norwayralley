using System;
using System.Collections.Generic;
using Rally.Core;
using Unity.Mathematics;

namespace Rally.World
{
    /// <summary>What the boats read from the world (TileBoatWorld in the game, a test world in the tests).</summary>
    public interface IBoatWorld
    {
        /// <summary>The terrain and water under <paramref name="p"/> are loaded.</summary>
        bool Ready(Utm33 p);
        /// <summary>Depth of the natural water at <paramref name="p"/> (0: land) and its surface (m a.s.l.); <paramref name="sea"/>: the sea, not a lake or river.</summary>
        float Water(Utm33 p, out float surface, out bool sea);
        /// <summary>The drawn ground (m a.s.l.).</summary>
        float Ground(Utm33 p);
        IRoadQuery Roads { get; }
        void Houses(Bounds25833 bounds, List<FootprintBox> output);
        /// <summary>Still lakes of the loaded tiles within <paramref name="radius"/> m (tile origin, lake; tile-local rings).</summary>
        void LakesNear(Utm33 p, double radius, List<(Utm33 origin, WaterBodies.Lake lake)> output);
    }

    /// <summary>One boat at rest: at a berth, on a mooring or on land on a cradle.</summary>
    public struct Boat
    {
        public BoatKind Kind;
        public BoatState State;
        public byte Hull, Tarp;
        public Utm33 Pos;
        /// <summary>Waterline height (afloat: the water's surface; on land: the keel on the cradle + draft).</summary>
        public float Y;
        /// <summary>Heading, radians clockwise from north.</summary>
        public float Yaw;
        /// <summary>On land: the ground under the cradle's lowest foot.</summary>
        public float Foot;
        public float Phase;
        public long Harbour;
        public bool Afloat => State != BoatState.OnLand;
    }

    /// <summary>A boat under way: back and forth on a checked straight course (sailboats on the sea, rowing boats and canoes on lakes).</summary>
    public struct BoatCourse
    {
        public BoatKind Kind;
        public BoatState State;
        public byte Hull;
        public Utm33 A, B;
        public float Y, Speed, Phase;
    }

    /// <summary>Counts for the log, the survey and the tests.</summary>
    public sealed class BoatStats
    {
        public int Harbours, Berths, Taken, Moored, OnLand, Covered, Capped;
        public int SkipLand, SkipWater, SkipRoad, SkipFerry, SkipPier, SkipOverlap, SkipHouse, SkipSlope, NotReady;
        public void Add(BoatStats o)
        {
            Harbours += o.Harbours; Berths += o.Berths; Taken += o.Taken; Moored += o.Moored; OnLand += o.OnLand; Covered += o.Covered; Capped += o.Capped;
            SkipLand += o.SkipLand; SkipWater += o.SkipWater; SkipRoad += o.SkipRoad; SkipFerry += o.SkipFerry; SkipPier += o.SkipPier;
            SkipOverlap += o.SkipOverlap; SkipHouse += o.SkipHouse; SkipSlope += o.SkipSlope; NotReady += o.NotReady;
        }
        public override string ToString() => FormattableString.Invariant(
            $"{Harbours} harbours, {Berths} berths, {Taken} at berths, {Moored} on moorings, {OnLand} on land, {Covered} covered, capped {Capped}; left out: over land {SkipLand}, over water {SkipWater}, road {SkipRoad}, ferry {SkipFerry}, pier {SkipPier}, overlap {SkipOverlap}, house {SkipHouse}, slope {SkipSlope}");
    }

    /// <summary>
    /// Where the boats go (tasks/plan_20261216_boats.md). Marinas: finger berths along the piers (fishing harbours: alongside),
    /// moorings where no pier is mapped, rows of boats on cradles on land in winter. Under way: sailboats on the sea across the
    /// wind, rowing boats and canoes on large lakes near the shore. Every boat is checked against the water, roads (and bridges),
    /// ferry lines, piers, houses and the other boats; <see cref="Survey"/> counts the same things independently.
    /// </summary>
    public static class BoatPlacement
    {
        public const float PierHalf = 1.0f, BerthGap = 0.5f, FingerGap = 0.7f, AlongsideGap = 1.5f, RoadMargin = 1.0f, LandRoadMargin = 2.0f;
        public const float FerryClear = 120f, SailFerryClear = 200f, MinDepth = 0.2f;
        public const int MaxStored = 80, MaxMoorings = 24;

        /// <summary>A footprint's sample points: centre, bow, stern and four points on the sides (world, EPSG:25833).</summary>
        public static void Samples(Utm33 c, float yaw, float length, float beam, Span<double2> into)
        {
            double2 f = new double2(math.sin(yaw), math.cos(yaw)), r = new double2(f.y, -f.x);
            double hl = length * 0.5, hw = beam * 0.5;
            var o = new double2(c.E, c.N);
            into[0] = o; into[1] = o + f * hl; into[2] = o - f * hl;
            into[3] = o + f * hl * 0.4 + r * hw; into[4] = o + f * hl * 0.4 - r * hw;
            into[5] = o - f * hl * 0.6 + r * hw; into[6] = o - f * hl * 0.6 - r * hw;
        }
        public const int SampleCount = 7;

        /// <summary>The boats of one harbour for a date. <paramref name="windFrom"/>: degrees, moored boats lie bow to the wind.</summary>
        public static void Harbour(Harbour h, DateTime localDate, bool summer, float windFrom, IBoatWorld w, Func<Utm33, float, bool> nearFerry,
            List<Boat> output, BoatStats st, IReadOnlyList<Boat> neighbours = null)
        {
            st.Harbours++;
            ulong day = BoatRules.Day(localDate), hid = (ulong)h.Id;
            var placed = new Placed();
            if (neighbours != null)   // the boats of harbours placed before (piers shared between two mapped marinas)
                foreach (var nb in neighbours)
                    if (math.distancesq(new double2(nb.Pos.E, nb.Pos.N), new double2(h.Centre.E, h.Centre.N)) < (h.Radius + 600.0) * (h.Radius + 600.0))
                        placed.Add(nb.Pos, nb.Yaw, BoatRules.Length(nb.Kind), BoatRules.Beam(nb.Kind));
            var houses = new List<FootprintBox>();
            float reach = math.max(h.Radius, 60f) + 200f;
            w.Houses(new Bounds25833(h.Centre.E - reach, h.Centre.N - reach, h.Centre.E + reach, h.Centre.N + reach), houses);
            var berths = Berths(h);
            st.Berths += berths.Count;
            int cap = h.Capacity > 0 ? h.Capacity : int.MaxValue;
            // afloat at the piers
            int afloat = 0;
            for (int b = 0; b < berths.Count; b++)
            {
                var be = berths[b];
                ulong seed = BoatRules.Hash(hid, (ulong)b);
                float take = BoatRules.Unit(BoatRules.Hash(seed, day));
                if (summer ? take >= BoatRules.SummerTaken : take >= BoatRules.WinterAfloat) continue;
                var kind = BoatRules.BerthKind(h.Kind, seed);
                if (afloat >= cap) { st.Capped++; continue; }
                bool along = h.Kind == HarbourKind.Fishing;
                float len = BoatRules.Length(kind), beam = BoatRules.Beam(kind);
                var c = h.Centre + (double2)(be.At + be.Out * (be.Offset + (along ? beam : len) * 0.5f));
                float yaw = along ? math.atan2(be.Dir.x, be.Dir.y) : math.atan2(-be.Out.x, -be.Out.y);
                var boat = new Boat
                {
                    Kind = kind, State = summer || kind == BoatKind.FishingBoat ? BoatState.Moored : BoatState.Covered,   // fishing boats work all winter, uncovered
                    Hull = BoatRules.HullColour(seed), Tarp = BoatRules.TarpColour(seed), Pos = c, Yaw = yaw,
                    Phase = BoatRules.Unit(seed ^ 0xB0B) * 6.2831853f, Harbour = h.Id,
                };
                if (PlaceAfloat(ref boat, h, w, nearFerry, houses, placed, st)) { output.Add(boat); afloat++; st.Taken++; if (boat.State == BoatState.Covered) st.Covered++; }
            }
            // moorings where no (or few) piers are mapped
            int want = Moorings(h, berths.Count, summer, hid, day);
            for (int m = 0, tries = 0; m < want && tries < want * 10 && afloat < cap; tries++)
            {
                ulong seed = BoatRules.Hash(hid, 100000UL + (ulong)tries);
                var kind = h.Kind == HarbourKind.Slipway ? (BoatRules.Unit(seed) < 0.6f ? BoatKind.Dinghy : BoatKind.Rowboat) : BoatRules.BerthKind(h.Kind, seed);
                if (!summer && kind != BoatKind.FishingBoat && BoatRules.Unit(seed ^ 0x33) > 0.5f) { m++; continue; }   // winter: half the moorings empty
                float ang = BoatRules.Unit(seed ^ 1) * 6.2831853f, r = h.Radius * 0.6f + 15f + BoatRules.Unit(seed ^ 2) * (h.Kind == HarbourKind.Slipway ? 30f : 130f);
                float yaw = math.radians(windFrom) + (BoatRules.Unit(seed ^ 3) - 0.5f) * 0.5f;
                var boat = new Boat
                {
                    Kind = kind, State = summer || kind == BoatKind.FishingBoat ? BoatState.Moored : BoatState.Covered,
                    Hull = BoatRules.HullColour(seed), Tarp = BoatRules.TarpColour(seed), Pos = h.Centre + new double2(math.sin(ang) * r, math.cos(ang) * r),
                    Yaw = yaw, Phase = BoatRules.Unit(seed ^ 0xB0B) * 6.2831853f, Harbour = h.Id,
                };
                if (PlaceAfloat(ref boat, h, w, nearFerry, houses, placed, st, 4f)) { output.Add(boat); afloat++; m++; st.Moored++; if (boat.State == BoatState.Covered) st.Covered++; }
            }
            if (!summer && h.Kind != HarbourKind.Fishing) Stored(h, berths, want, w, houses, placed, output, st);
        }

        /// <summary>Moorings wanted: few where piers give berths, more at a harbour mapped as a point only.</summary>
        static int Moorings(Harbour h, int berths, bool summer, ulong hid, ulong day)
        {
            float u = BoatRules.Unit(BoatRules.Hash(hid, 77));
            int n = h.Kind switch { HarbourKind.Slipway => 1 + (int)(u * 3), HarbourKind.Fishing => 3 + (int)(u * 4), HarbourKind.Harbour => 4 + (int)(u * 6), _ => 8 + (int)(u * 10) };
            if (berths >= 20) n /= 4; else if (berths > 0) n /= 2;
            if (h.Capacity > 0) n = math.min(n, h.Capacity);
            return math.min(n, MaxMoorings);
        }

        /// <summary>A berth: a point on a pier's side, the unit direction out over the water and along the pier, and the gap to the boat's near end.</summary>
        public struct Berth { public float2 At, Out, Dir; public float Offset; }

        /// <summary>Berths along every pier of a harbour, both sides, finger spacing (alongside for fishing harbours).</summary>
        public static List<Berth> Berths(Harbour h)
        {
            var list = new List<Berth>();
            bool along = h.Kind == HarbourKind.Fishing;
            float step = along ? BoatRules.Length(BoatKind.FishingBoat) + AlongsideGap : BoatRules.Beam(BoatKind.Sailboat) + FingerGap;
            foreach (var p in h.Piers)
            {
                int n = p.Points.Count;
                float half = p.Area ? 0f : PierHalf;
                for (int i = 0; i + 1 < n; i++)
                {
                    float2 a = p.Points[i], b = p.Points[i + 1], d = b - a;
                    float len = math.length(d);
                    if (len < step) continue;
                    d /= len;
                    var nrm = new float2(-d.y, d.x);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        if (p.Area && side == 1) continue;   // an area outline: one side is the pier itself (checked again by PierHit)
                        for (float s = step * 0.5f + 0.5f; s <= len - step * 0.5f; s += step)
                            list.Add(new Berth { At = a + d * s + nrm * side * half, Out = nrm * side, Dir = d, Offset = BerthGap });
                    }
                }
            }
            return list;
        }

        /// <summary>The hulls placed so far (oriented boxes with a margin, the same test as <see cref="Survey"/>), in an 8 m grid.</summary>
        sealed class Placed
        {
            const float Margin = 0.3f;
            readonly Dictionary<long, List<Boat>> grid = new Dictionary<long, List<Boat>>();
            static long Key(int i, int j) => ((long)i << 32) ^ (uint)j;
            static Boat Box(Utm33 c, float yaw, float len, float beam) => new Boat { Pos = c, Yaw = yaw, Kind = BoatKind.Motorboat, Hull = 0, Y = len, Foot = beam };
            public bool Hits(Utm33 c, float yaw, float len, float beam)
            {
                int i0 = (int)math.floor(c.E / 8), j0 = (int)math.floor(c.N / 8);
                for (int dj = -2; dj <= 2; dj++)
                    for (int di = -2; di <= 2; di++)
                        if (grid.TryGetValue(Key(i0 + di, j0 + dj), out var l))
                            foreach (var o in l)
                                if (Overlap(c, yaw, len * 0.5f + Margin, beam * 0.5f + Margin, o.Pos, o.Yaw, o.Y * 0.5f, o.Foot * 0.5f)) return true;
                return false;
            }
            public void Add(Utm33 c, float yaw, float len, float beam)
            {
                long k = Key((int)math.floor(c.E / 8), (int)math.floor(c.N / 8));
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Boat>();
                l.Add(Box(c, yaw, len, beam));
            }
        }

        /// <summary>Two oriented boxes (centre, heading, half length, half beam) overlap (separating axes).</summary>
        public static bool Overlap(Utm33 pa, float ya, float hla, float hwa, Utm33 pb, float yb, float hlb, float hwb)
        {
            var d = new double2(pb.E - pa.E, pb.N - pa.N);
            if (math.lengthsq(d) > math.square((double)(hla + hwa + hlb + hwb))) return false;
            double2 fa = new double2(math.sin(ya), math.cos(ya)), ra = new double2(fa.y, -fa.x), fb = new double2(math.sin(yb), math.cos(yb)), rb = new double2(fb.y, -fb.x);
            Span<double2> axes = stackalloc double2[4];
            axes[0] = fa; axes[1] = ra; axes[2] = fb; axes[3] = rb;
            for (int k = 0; k < 4; k++)
            {
                var ax = axes[k];
                double r1 = hla * math.abs(math.dot(fa, ax)) + hwa * math.abs(math.dot(ra, ax));
                double r2 = hlb * math.abs(math.dot(fb, ax)) + hwb * math.abs(math.dot(rb, ax));
                if (math.abs(math.dot(d, ax)) > r1 + r2) return false;
            }
            return true;
        }

        /// <summary>A sample point inside a pier (an area pier's outline, or within the half width of a pier line plus <paramref name="margin"/>).</summary>
        public static bool PierHit(Harbour h, double2 p, float margin)
        {
            var q = (float2)(p - new double2(h.Centre.E, h.Centre.N));
            foreach (var pier in h.Piers)
            {
                float lim = (pier.Area ? 0f : PierHalf) + margin;
                if (!pier.Near(q, lim)) continue;
                if (Geometry2D.PolylineDist2(q, pier.Points) < lim * lim) return true;
                if (pier.Area && pier.Points.Count >= 3 && Geometry2D.PointInRing(q, pier.Points)) return true;
            }
            return false;
        }

        /// <summary>On or within <paramref name="margin"/> of a road's carriageway and shoulder (bridges and quays included).</summary>
        public static bool RoadHit(IRoadQuery roads, double2 p, float margin)
            => roads != null && roads.Nearest(new Utm33(p.x, p.y), 40, out var hit) && !hit.Tunnel && hit.Distance < hit.Half + RoadConstants.ShoulderOf(hit.Half) + margin;

        static bool PlaceAfloat(ref Boat b, Harbour h, IBoatWorld w, Func<Utm33, float, bool> nearFerry, List<FootprintBox> houses, Placed placed, BoatStats st, float shoreClear = 0f)
        {
            float len = BoatRules.Length(b.Kind), beam = BoatRules.Beam(b.Kind);
            if (!w.Ready(b.Pos)) { st.NotReady++; return false; }
            Span<double2> s = stackalloc double2[SampleCount];
            Samples(b.Pos, b.Yaw, len + shoreClear * 2, beam + shoreClear * 2, s);
            float surface = 0f;
            for (int i = 0; i < SampleCount; i++)
            {
                float d = w.Water(new Utm33(s[i].x, s[i].y), out float sf, out _);
                if (d < MinDepth) { st.SkipLand++; return false; }
                if (i == 0) surface = sf;
            }
            if (shoreClear > 0f) Samples(b.Pos, b.Yaw, len, beam, s);
            for (int i = 0; i < SampleCount; i++) if (RoadHit(w.Roads, s[i], RoadMargin)) { st.SkipRoad++; return false; }
            for (int i = 0; i < SampleCount; i++) if (PierHit(h, s[i], 0.25f)) { st.SkipPier++; return false; }
            if (nearFerry != null && nearFerry(b.Pos, FerryClear)) { st.SkipFerry++; return false; }
            if (placed.Hits(b.Pos, b.Yaw, len, beam)) { st.SkipOverlap++; return false; }
            placed.Add(b.Pos, b.Yaw, len, beam);
            b.Y = surface;
            return true;
        }

        /// <summary>Winter: the harbour's boats on cradles in rows on flat land near the water, the same boats (berth seeds) as in summer.</summary>
        static void Stored(Harbour h, List<Berth> berths, int moorings, IBoatWorld w, List<FootprintBox> houses, Placed placed, List<Boat> output, BoatStats st)
        {
            ulong hid = (ulong)h.Id;
            int summerBoats = (int)math.round((berths.Count + moorings) * BoatRules.SummerTaken);
            if (h.Capacity > 0) summerBoats = math.min(summerBoats, h.Capacity);
            int want = math.min(MaxStored, (int)math.round(summerBoats * BoatRules.WinterOnLand));
            if (want <= 0) return;
            // rows along the main pier's direction (or north), side by side, aisles between the rows
            float2 axis = new float2(1, 0);
            float best = 0f;
            foreach (var p in h.Piers)
                for (int i = 0; i + 1 < p.Points.Count; i++) { float2 d = p.Points[i + 1] - p.Points[i]; float l = math.length(d); if (l > best) { best = l; axis = d / l; } }
            float2 across = new float2(-axis.y, axis.x);
            float search = math.clamp(h.Radius + 60f, 90f, 260f);
            const float side = 3.2f;
            var cand = new List<(float d, int i, int j)>();
            float rowStep = BoatRules.Length(BoatKind.Sailboat) + 3f;
            int ni = (int)(search / side), nj = (int)(search / rowStep);
            for (int j = -nj; j <= nj; j++)
                for (int i = -ni; i <= ni; i++)
                {
                    float2 q = axis * (i * side) + across * (j * rowStep);
                    float d = math.length(q);
                    if (d <= search) cand.Add((d, i, j));
                }
            cand.Sort((a, b) => a.d.CompareTo(b.d));
            int n = 0, k = 0;
            Span<double2> s = stackalloc double2[SampleCount];
            foreach (var (_, i, j) in cand)
            {
                if (n >= want) break;
                ulong seed = BoatRules.Hash(hid, (ulong)(k % math.max(1, berths.Count + moorings)));
                var kind = BoatRules.BerthKind(h.Kind, seed);
                if (kind == BoatKind.FishingBoat) kind = BoatKind.Motorboat;
                float len = BoatRules.Length(kind), beam = BoatRules.Beam(kind);
                float2 q = axis * (i * side) + across * (j * rowStep);
                var c = h.Centre + (double2)q;
                float yaw = math.atan2(across.x, across.y);
                if (!w.Ready(c)) { st.NotReady++; continue; }
                Samples(c, yaw, len + 1f, beam + 0.6f, s);
                float lo = float.MaxValue, hi = float.MinValue;
                bool ok = true;
                for (int t = 0; t < SampleCount && ok; t++)
                {
                    var u = new Utm33(s[t].x, s[t].y);
                    if (w.Water(u, out _, out _) > 0f) { st.SkipWater++; ok = false; break; }
                    float g = w.Ground(u);
                    if (float.IsNaN(g) || g < Water.SeaLevel + 0.5f) { st.SkipWater++; ok = false; break; }
                    lo = math.min(lo, g); hi = math.max(hi, g);
                }
                if (!ok) continue;
                if (hi - lo > 0.8f) { st.SkipSlope++; continue; }
                for (int t = 0; t < SampleCount && ok; t++) if (RoadHit(w.Roads, s[t], LandRoadMargin)) { st.SkipRoad++; ok = false; }
                if (!ok) continue;
                for (int t = 0; t < SampleCount && ok; t++) if (PierHit(h, s[t], 0.5f)) { st.SkipPier++; ok = false; }
                if (!ok) continue;
                for (int t = 0; t < SampleCount && ok; t++) if (InHouse(houses, s[t], 1.5f)) { st.SkipHouse++; ok = false; }
                if (!ok) continue;
                if (placed.Hits(c, yaw, len, beam)) { st.SkipOverlap++; continue; }
                placed.Add(c, yaw, len, beam);
                output.Add(new Boat
                {
                    Kind = kind, State = BoatState.OnLand, Hull = BoatRules.HullColour(seed), Tarp = BoatRules.TarpColour(seed), Pos = c, Yaw = yaw,
                    Y = hi + Cradle + BoatRules.Draft(kind), Foot = lo, Harbour = h.Id,
                });
                n++; k++; st.OnLand++; st.Covered++;
            }
        }

        /// <summary>Keel height over the highest ground under a stored boat (the cradle).</summary>
        public const float Cradle = 0.6f;

        public static bool InHouse(List<FootprintBox> houses, double2 p, float margin)
        {
            foreach (var b in houses)
            {
                double2 d = p - b.Centre;
                float s = math.sin(b.Yaw), c = math.cos(b.Yaw);
                double along = d.x * s + d.y * c, across = d.x * c - d.y * s;
                if (math.abs(along) < b.HalfLength + margin && math.abs(across) < b.HalfWidth + margin) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ under way

        public const double SailCellM = 1000, RowCellM = 400;
        public const float SailChance = 0.3f, RowChanceNearHouses = 0.35f, RowChance = 0.05f;
        public const int MaxSailing = 6, MaxRowing = 8;

        /// <summary>Sailboats on the sea within <paramref name="radius"/> m: one 1 km cell in ~3 has one, sailing across the wind (toward <paramref name="windFrom"/> + 90° or − 90°).</summary>
        public static void Sailing(Utm33 focus, double radius, DateTime localDate, float windFrom, float windMs, IBoatWorld w,
            Func<Utm33, float, bool> nearFerry, List<BoatCourse> output)
        {
            ulong day = BoatRules.Day(localDate);
            int i0 = (int)math.floor((focus.E - radius) / SailCellM), i1 = (int)math.floor((focus.E + radius) / SailCellM);
            int j0 = (int)math.floor((focus.N - radius) / SailCellM), j1 = (int)math.floor((focus.N + radius) / SailCellM);
            var cells = new List<(double d, int i, int j)>();
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    double cx = (i + 0.5) * SailCellM - focus.E, cy = (j + 0.5) * SailCellM - focus.N;
                    cells.Add((cx * cx + cy * cy, i, j));
                }
            cells.Sort((a, b) => a.d.CompareTo(b.d));
            int start = output.Count;
            foreach (var (_, i, j) in cells)
            {
                if (output.Count - start >= MaxSailing) break;
                ulong seed = BoatRules.Hash((ulong)(uint)i, (ulong)(uint)j, day ^ 0x5A11);
                if (BoatRules.Unit(seed) >= SailChance) continue;
                var mid = new Utm33((i + BoatRules.Unit(seed ^ 1)) * SailCellM, (j + BoatRules.Unit(seed ^ 2)) * SailCellM);
                if (math.distancesq(new double2(mid.E, mid.N), new double2(focus.E, focus.N)) > radius * radius) continue;
                float len = 250f + BoatRules.Unit(seed ^ 3) * 450f;
                float side = BoatRules.Unit(seed ^ 4) < 0.5f ? 1f : -1f;
                for (int attempt = 0; attempt < 4; attempt++)
                {
                    float hd = math.radians(windFrom + side * 90f + (BoatRules.Unit(seed ^ 5) - 0.5f) * 50f) + (attempt == 1 || attempt == 3 ? math.PI : 0f);
                    float l = attempt >= 2 ? len * 0.5f : len;
                    var dir = new double2(math.sin(hd), math.cos(hd));
                    var a = mid + (-dir * l * 0.5); var b = mid + dir * l * 0.5;
                    if (!SeaCourse(a, b, w, nearFerry, out float y)) continue;
                    if (TooClose(output, start, a, b, 60)) continue;
                    output.Add(new BoatCourse { Kind = BoatKind.Sailboat, State = BoatState.Sailing, Hull = BoatRules.HullColour(seed), A = a, B = b, Y = y, Speed = BoatRules.SailSpeed(windMs), Phase = BoatRules.Unit(seed ^ 6) });
                    break;
                }
            }
        }

        /// <summary>A sailing course: sea along it and 40 m to either side, no road (bridge) within 60 m, ferry lines 200 m off.</summary>
        static bool SeaCourse(Utm33 a, Utm33 b, IBoatWorld w, Func<Utm33, float, bool> nearFerry, out float y)
        {
            y = Water.SeaLevel;
            var d = b.Minus(a);
            double l = math.length(d);
            var dir = d / l; var r = new double2(dir.y, -dir.x);
            int n = (int)math.ceil(l / 20);
            for (int k = 0; k <= n; k++)
            {
                var p = a + d * ((double)k / n);
                for (int o = -1; o <= 1; o++)
                {
                    var q = p + r * (o * 40.0);
                    if (!w.Ready(q)) return false;
                    if (w.Water(q, out float sf, out bool sea) < MinDepth || !sea) return false;
                    if (o == 0 && k == 0) y = sf;
                }
                if (w.Roads != null && w.Roads.AnyNear(p, 60)) return false;
                if (nearFerry != null && nearFerry(p, SailFerryClear)) return false;
            }
            return true;
        }

        static bool TooClose(List<BoatCourse> list, int start, Utm33 a, Utm33 b, double minD)
        {
            for (int k = start; k < list.Count; k++)
                if (SegmentDistance(new double2(a.E, a.N), new double2(b.E, b.N), new double2(list[k].A.E, list[k].A.N), new double2(list[k].B.E, list[k].B.N)) < minD) return true;
            return false;
        }

        public static double SegmentDistance(double2 a, double2 b, double2 c, double2 d)
        {
            static double PointSeg(double2 p, double2 s, double2 e)
            {
                var se = e - s; double l2 = math.lengthsq(se);
                double t = l2 > 0 ? math.saturate(math.dot(p - s, se) / l2) : 0;
                return math.distance(p, s + se * t);
            }
            static double Cross(double2 u, double2 v) => u.x * v.y - u.y * v.x;
            double d1 = Cross(b - a, c - a), d2 = Cross(b - a, d - a), d3 = Cross(d - c, a - c), d4 = Cross(d - c, b - c);
            if (d1 * d2 < 0 && d3 * d4 < 0) return 0;
            return math.min(math.min(PointSeg(a, c, d), PointSeg(b, c, d)), math.min(PointSeg(c, a, b), PointSeg(d, a, b)));
        }

        /// <summary>Rowing boats and canoes on still lakes of 2 km² or more, 15–150 m from the shore, mostly near houses (cabins, villages).</summary>
        public static void Rowing(Utm33 focus, double radius, DateTime localDate, IBoatWorld w, List<BoatCourse> output)
        {
            var lakes = new List<(Utm33 origin, WaterBodies.Lake lake)>();
            w.LakesNear(focus, radius + 500, lakes);
            lakes.RemoveAll(x => x.lake.Flowing || !Large(x.lake));
            if (lakes.Count == 0) return;
            ulong day = BoatRules.Day(localDate);
            int i0 = (int)math.floor((focus.E - radius) / RowCellM), i1 = (int)math.floor((focus.E + radius) / RowCellM);
            int j0 = (int)math.floor((focus.N - radius) / RowCellM), j1 = (int)math.floor((focus.N + radius) / RowCellM);
            var cells = new List<(double d, int i, int j)>();
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    double cx = (i + 0.5) * RowCellM - focus.E, cy = (j + 0.5) * RowCellM - focus.N;
                    cells.Add((cx * cx + cy * cy, i, j));
                }
            cells.Sort((a, b) => a.d.CompareTo(b.d));
            int start = output.Count;
            var houses = new List<FootprintBox>();
            foreach (var (_, i, j) in cells)
            {
                if (output.Count - start >= MaxRowing) break;
                ulong seed = BoatRules.Hash((ulong)(uint)i, (ulong)(uint)j, day ^ 0x20E);
                float u = BoatRules.Unit(seed);
                if (u >= RowChanceNearHouses) continue;
                var p = new Utm33((i + BoatRules.Unit(seed ^ 1)) * RowCellM, (j + BoatRules.Unit(seed ^ 2)) * RowCellM);
                if (!w.Ready(p)) continue;
                int li = LakeAt(lakes, p);
                if (li < 0) continue;
                float shore = ShoreDistance(lakes[li], p);
                if (shore < 15f || shore > 150f) continue;
                houses.Clear();
                w.Houses(new Bounds25833(p.E - 400, p.N - 400, p.E + 400, p.N + 400), houses);
                if (houses.Count == 0 && u >= RowChance) continue;
                var kind = BoatRules.Unit(seed ^ 3) < 0.65f ? BoatKind.Rowboat : BoatKind.Canoe;
                bool still = kind == BoatKind.Rowboat && BoatRules.Unit(seed ^ 4) < 0.3f;   // fishing, at rest
                float hd = BoatRules.Unit(seed ^ 5) * 6.2831853f, l = still ? 0f : 40f + BoatRules.Unit(seed ^ 6) * 120f;
                var dir = new double2(math.sin(hd), math.cos(hd));
                var a = p + (-dir * l * 0.5); var b = p + dir * l * 0.5;
                if (!LakeCourse(lakes[li], a, b, w, out float y)) continue;
                if (TooClose(output, start, a, b, 30)) continue;
                output.Add(new BoatCourse { Kind = kind, State = BoatState.Rowing, Hull = BoatRules.HullColour(seed), A = a, B = b, Y = y, Speed = still ? 0f : kind == BoatKind.Canoe ? 1.2f : 0.9f, Phase = BoatRules.Unit(seed ^ 7) });
            }
        }

        public static float Area(List<float2> ring) => math.abs(Geometry2D.SignedArea2(ring)) * 0.5f;
        /// <summary>A large lake: 2 km² or more, or a piece of one cut at the bake's cell edges (both sides ≥ 1.5 km).</summary>
        public static bool Large(WaterBodies.Lake l) => l.Ring != null && l.Ring.Count >= 3 && (Area(l.Ring) >= BoatRules.LargeLakeM2 || math.cmin(l.Max - l.Min) >= 1500f);

        static int LakeAt(List<(Utm33 origin, WaterBodies.Lake lake)> lakes, Utm33 p)
        {
            for (int k = 0; k < lakes.Count; k++) if (lakes[k].lake.Contains((float2)p.Minus(lakes[k].origin))) return k;
            return -1;
        }

        static float ShoreDistance((Utm33 origin, WaterBodies.Lake lake) l, Utm33 p)
        {
            var q = (float2)p.Minus(l.origin);
            var ring = l.lake.Ring;
            float d2 = Geometry2D.PolylineDist2(q, ring);
            float2 a = ring[ring.Count - 1], ab = ring[0] - a;
            float t = math.lengthsq(ab) > 1e-9f ? math.saturate(math.dot(q - a, ab) / math.lengthsq(ab)) : 0f;
            return math.sqrt(math.min(d2, math.distancesq(q, a + ab * t)));
        }

        static bool LakeCourse((Utm33 origin, WaterBodies.Lake lake) l, Utm33 a, Utm33 b, IBoatWorld w, out float y)
        {
            y = l.lake.Level;
            var d = b.Minus(a);
            double len = math.length(d);
            int n = math.max(1, (int)math.ceil(len / 10));
            for (int k = 0; k <= n; k++)
            {
                var p = a + d * ((double)k / n);
                if (!l.lake.Contains((float2)p.Minus(l.origin)) || ShoreDistance(l, p) < 12f) return false;
                if (w.Water(p, out float sf, out _) < MinDepth) return false;   // islands
                if (k == 0) y = sf;
                if (w.Roads != null && w.Roads.AnyNear(p, 30)) return false;
            }
            return true;
        }

        /// <summary>Where a boat under way is at <paramref name="t"/> s (the scene clock): back and forth from A to B; heading turns over ~8 s at each end.</summary>
        public static void Pose(in BoatCourse c, double t, out Utm33 pos, out float yaw)
        {
            var d = c.B.Minus(c.A);
            double len = math.length(d);
            float baseYaw = len > 0.01 ? (float)math.atan2(d.x, d.y) : c.Phase * 6.2831853f;
            if (c.Speed <= 0f || len < 1) { pos = c.A + d * 0.5; yaw = baseYaw + 0.3f * math.sin((float)(t * 0.05) + c.Phase * 6.28f); return; }
            double period = 2 * len / c.Speed;
            double ph = (t / period + c.Phase) % 1.0;
            if (ph < 0) ph += 1;
            double s = ph < 0.5 ? ph * 2 : 2 - ph * 2;
            pos = c.A + d * s;
            float turn = (float)math.min(0.1, 8.0 / period);   // the turn's share of the period
            float p = (float)ph, off;
            if (p < 0.25f) off = math.PI + math.PI * math.smoothstep(0f, 1f, (p + turn * 0.5f) / turn);          // finishing the turn at A
            else if (p < 0.75f) off = math.PI * math.smoothstep(0f, 1f, (p - 0.5f + turn * 0.5f) / turn);          // the turn at B
            else off = math.PI + math.PI * math.smoothstep(0f, 1f, (p - 1f + turn * 0.5f) / turn);                 // starting the turn at A
            yaw = baseYaw + off;
        }

        // ------------------------------------------------------------------ survey

        /// <summary>The independent check (must all be 0): afloat boats over land, stored boats over water, boats on a road / shoulder, pairs whose hulls overlap (oriented boxes), boats within 100 m of a ferry line.</summary>
        public sealed class SurveyResult
        {
            public int Boats, OnLand, InWater, OnRoad, Overlap, OnFerry;
            public override string ToString() => FormattableString.Invariant($"{Boats} boats: afloat over land {OnLand}, stored over water {InWater}, on roads {OnRoad}, overlapping {Overlap}, on ferry lines {OnFerry}");
        }

        public static SurveyResult Survey(List<Boat> boats, IBoatWorld w, Func<Utm33, float, bool> nearFerry, List<string> report = null)
        {
            var r = new SurveyResult { Boats = boats.Count };
            Span<double2> s = stackalloc double2[SampleCount];
            foreach (var b in boats)
            {
                float len = BoatRules.Length(b.Kind), beam = BoatRules.Beam(b.Kind);
                Samples(b.Pos, b.Yaw, len, beam, s);
                bool land = false, water = false, road = false;
                for (int i = 0; i < SampleCount; i++)
                {
                    var u = new Utm33(s[i].x, s[i].y);
                    float d = w.Water(u, out _, out _);
                    if (b.Afloat && d <= 0.05f) land = true;
                    if (!b.Afloat && d > 0f) water = true;
                    if (w.Roads != null && w.Roads.Nearest(u, 40, out var hit) && !hit.Tunnel && hit.Distance < hit.Half + RoadConstants.ShoulderOf(hit.Half)) road = true;
                }
                if (land) { r.OnLand++; report?.Add($"afloat over land: {b.Kind} {b.Pos} harbour {b.Harbour}"); }
                if (water) { r.InWater++; report?.Add($"stored over water: {b.Kind} {b.Pos} harbour {b.Harbour}"); }
                if (road) { r.OnRoad++; report?.Add($"on a road: {b.Kind} {b.Pos} harbour {b.Harbour}"); }
                if (nearFerry != null && nearFerry(b.Pos, 100f)) { r.OnFerry++; report?.Add($"on a ferry line: {b.Kind} {b.Pos}"); }
            }
            for (int i = 0; i < boats.Count; i++)
                for (int j = i + 1; j < boats.Count; j++)
                {
                    var a = boats[i]; var b = boats[j];
                    if (math.distancesq(new double2(a.Pos.E, a.Pos.N), new double2(b.Pos.E, b.Pos.N)) > 400) continue;
                    if (BoxesOverlap(a, b)) { r.Overlap++; report?.Add($"overlap: {a.Kind} {a.Pos} / {b.Kind} {b.Pos}"); }
                }
            return r;
        }

        /// <summary>Two hulls' oriented boxes (length × beam) overlap (separating axes).</summary>
        public static bool BoxesOverlap(in Boat a, in Boat b)
            => Overlap(a.Pos, a.Yaw, BoatRules.Length(a.Kind) * 0.5f, BoatRules.Beam(a.Kind) * 0.5f, b.Pos, b.Yaw, BoatRules.Length(b.Kind) * 0.5f, BoatRules.Beam(b.Kind) * 0.5f);
    }
}
