using System;
using System.Collections;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Traffic
{
    /// <summary>What the planner reads of the world; EPSG:25833, metres above the sea.</summary>
    public interface IParkedMap
    {
        /// <summary>The map features and the ways of a coarse tile; false until they and its drawn roads are in.</summary>
        bool Tile(TileKey key, out Features features, out RoadGraphData ways);
        RoadGraph Roads { get; }
        /// <summary>The ground by the coarse terrain alone, the same whatever is loaded round the camera; NaN unknown.</summary>
        float PlanGround(double2 p);
        bool Dry(double2 p);
        /// <summary>What stands in a box (x, y, radius): trees, posts, poles.</summary>
        void Obstacles(Bounds25833 box, List<double3> output);
        /// <summary>Bus stops and crossings (x, y, metres to keep off along the street).</summary>
        void Stops(Bounds25833 box, List<double3> output);
        /// <summary>The mapped car park at a point is drawn.</summary>
        bool LotDrawn(double2 p);
        /// <summary>A field in work or a pasture.</summary>
        bool Farmed(double2 p);
        /// <summary>A box (middle, unit forward, half length and width) meets a house as it is drawn (its outline may differ from the mapped one).</summary>
        bool InHouse(double2 p, double2 f, float halfLength, float halfWidth);
    }

    /// <summary>A place where a car stands when it is taken (<see cref="ParkedRules.Taken"/>).</summary>
    public struct ParkedSpot
    {
        public double2 P;
        /// <summary>Its heading: forward = (sin, cos) in (E, N).</summary>
        public float Yaw;
        public ulong Seed;
        public ParkedKind Kind;
        public byte Type;
        /// <summary>The road surface a street car stands by (m), else NaN.</summary>
        public float Level;
        public double2 Forward => new double2(math.sin(Yaw), math.cos(Yaw));
        public VehicleType Vehicle => VehicleSheet.All[Type];
    }

    /// <summary>
    /// The parking spots of one <see cref="CellM"/> m cell, in steps (tasks/plan_20261226_parked_cars.md): by the houses, on the mapped car parks, along the small streets, at the
    /// mouths of tracks. A spot lies wholly in its own cell and every choice comes from the map's ids, so neither the order the cells load in nor the player changes it. Whatever stands in the way
    /// or cannot be judged (a height that is not known) leaves the spot out.
    /// </summary>
    public sealed class ParkedPlanner
    {
        public const double CellM = 128.0;
        /// <summary>How far round its cell a plan reads: the longest house, a road's width, a car's length.</summary>
        public const double ReadM = 60.0;
        public const int MaxHomes = 40, MaxLots = 60, MaxStreet = 40;
        /// <summary>Along the street: a car's length and the room to get out; clear of a junction's or a drive's carriageway (the 5 m rule); a yard car's room to the road's band (the snowbank).</summary>
        public const double SlotM = 6.3, JunctionClear = 5.0, YardClear = 2.4;
        public const float StallW = 2.5f, StallL = 5.0f, AisleM = 6.0f;
        /// <summary>Steepest along and across, on the coarse ground; and the least a car on its own wheels stands off a plane (m).</summary>
        public const float MaxPitch = 0.17f, MaxRoll = 0.13f, MaxTwist = 0.06f;

        sealed class House
        {
            public Building B; public double2 C, U; public double HL, HW; public HouseKind Kind; public bool Shop, Small, Barn; public float Area;
        }
        struct Line { public double2 A, B; public double Half; }

        readonly List<House> houses = new List<House>();
        readonly Stack<House> pool = new Stack<House>();
        readonly List<Line> lines = new List<Line>();
        readonly List<List<Utm33>> closed = new List<List<Utm33>>();
        readonly List<double3> obstacles = new List<double3>(), stops = new List<double3>();
        readonly List<double2> drives = new List<double2>();
        readonly List<(RoadArea a, double2 c)> lots = new List<(RoadArea, double2)>();
        readonly List<(double score, double2 p, double2 f)> tries = new List<(double, double2, double2)>();
        readonly List<(Features f, RoadGraphData w)> tiles = new List<(Features, RoadGraphData)>();
        readonly HashSet<long> seen = new HashSet<long>();
        readonly HashSet<(long, double)> seenHouses = new HashSet<(long, double)>();   // a way and a relation may have the same number
        IParkedMap map; List<ParkedSpot> output;
        double2 lo, hi;
        double2 mid;

        /// <summary>Why places were left out, by kind, over every plan made (the survey).</summary>
        public readonly int[,] Refused = new int[Enum.GetValues(typeof(ParkedKind)).Length, Enum.GetValues(typeof(Why)).Length];
        public enum Why { None, Cell, Car, House, Road, Junction, Deck, Line, Closed, Obstacle, Stop, Drive, Water, Ground, Slope, Bend, Farmed, Lot, Behind }

        public static int2 CellOf(double2 p) => (int2)math.floor(p / CellM);
        public static Bounds25833 BoundsOf(int2 cell) => new Bounds25833(cell.x * CellM, cell.y * CellM, (cell.x + 1) * CellM, (cell.y + 1) * CellM);
        static double2 P(Utm33 p) => new double2(p.E, p.N);
        static Utm33 U(double2 p) => new Utm33(p.x, p.y);
        static double2 Right(double2 f) => new double2(f.y, -f.x);

        /// <summary>Everything a cell reads is in.</summary>
        public static bool Ready(IParkedMap map, int2 cell)
        {
            var b = BoundsOf(cell);
            for (int k = 0; k < 4; k++)
                if (!map.Tile(TileKey.At(TileKind.Coarse, new Utm33(((k & 1) == 0 ? b.MinE - ReadM : b.MaxE + ReadM), (k & 2) == 0 ? b.MinN - ReadM : b.MaxN + ReadM)), out _, out _)) return false;
            return true;
        }

        /// <summary>Plans a cell into <paramref name="spots"/> (tests, surveys): all at once.</summary>
        public void Plan(IParkedMap world, int2 cell, List<ParkedSpot> spots) { for (var it = Steps(world, cell, spots); it.MoveNext();) { } }

        public IEnumerator Steps(IParkedMap world, int2 cell, List<ParkedSpot> spots)
        {
            map = world; output = spots; spots.Clear();
            var b = BoundsOf(cell); lo = new double2(b.MinE, b.MinN); hi = new double2(b.MaxE, b.MaxN); mid = (lo + hi) * 0.5;
            foreach (var h in houses) { h.B = null; pool.Push(h); }
            houses.Clear(); lines.Clear(); closed.Clear(); obstacles.Clear(); stops.Clear(); drives.Clear(); lots.Clear(); tiles.Clear(); seen.Clear(); seenHouses.Clear();
            for (int k = 0; k < 4; k++)
            {
                if (!map.Tile(TileKey.At(TileKind.Coarse, new Utm33((k & 1) == 0 ? b.MinE - ReadM : b.MaxE + ReadM, (k & 2) == 0 ? b.MinN - ReadM : b.MaxN + ReadM)), out var f, out var w)) yield break;
                if (!tiles.Exists(t => ReferenceEquals(t.f, f))) tiles.Add((f, w));
            }
            foreach (var t in tiles)
            {
                for (var it = GatherFeatures(t.f); it.MoveNext();) yield return null;
                for (var it = GatherWays(t.w); it.MoveNext();) yield return null;
            }
            Landmarks.OutlinesIn(lo, hi, (p, q, half) => lines.Add(new Line { A = p, B = q, Half = half + 0.7 }));   // + 0.3 in Check: a metre
            houses.Sort((x, y) => x.B.Id.CompareTo(y.B.Id));
            lots.Sort((x, y) => x.a.Id.CompareTo(y.a.Id));
            var wide = new Bounds25833(lo.x - 5, lo.y - 5, hi.x + 5, hi.y + 5);
            map.Obstacles(wide, obstacles);
            map.Stops(new Bounds25833(lo.x - 25, lo.y - 25, hi.x + 25, hi.y + 25), stops);
            yield return null;
            foreach (var h in houses)
            {
                if (output.Count >= MaxHomes) break;
                if (!In(h.C, 0) || h.Small) continue;
                for (var it = AtHouse(h); it.MoveNext();) yield return null;
                yield return null;
            }
            int before = output.Count;
            foreach (var (a, c) in lots)
                for (var it = OnLot(a, c, before + MaxLots); it.MoveNext();) yield return null;
            before = output.Count;
            foreach (var t in tiles)
                foreach (var w in t.w.Ways)
                {
                    if (output.Count >= before + MaxStreet) yield break;
                    bool gate = w.Kind == "track";
                    if (!gate && w.Kind != "residential" && w.Kind != "living_street" && w.Kind != "unclassified" || !Near(w.Nodes, 0) || !seen.Add(w.Id)) continue;
                    if (gate) AtGate(w);
                    else for (var it = AlongStreet(w, before + MaxStreet); it.MoveNext();) yield return null;
                    yield return null;
                }
        }

        // ---- the map round the cell ------------------------------------------------------------------------------------

        bool In(double2 p, double more) => math.all(p >= lo - more) && math.all(p < hi + more);

        /// <summary>A line's or ring's box meets the cell (with <paramref name="more"/> m round it).</summary>
        bool Near(List<Utm33> pts, double more)
        {
            if (pts == null || pts.Count == 0) return false;
            double x0 = double.MaxValue, y0 = x0, x1 = double.MinValue, y1 = x1;
            for (int i = 0; i < pts.Count; i++) { var p = pts[i]; if (p.E < x0) x0 = p.E; if (p.E > x1) x1 = p.E; if (p.N < y0) y0 = p.N; if (p.N > y1) y1 = p.N; }
            return x1 > lo.x - more && x0 < hi.x + more && y1 > lo.y - more && y0 < hi.y + more;
        }

        void AddLine(List<Utm33> pts, double half)
        {
            for (int i = 1; i < pts.Count; i++)
            {
                double2 a = P(pts[i - 1]), c = P(pts[i]);
                if (math.all(math.max(a, c) > lo - 10) && math.all(math.min(a, c) < hi + 10)) lines.Add(new Line { A = a, B = c, Half = half });
            }
        }

        IEnumerator GatherFeatures(Features f)
        {
            int n = 0;
            foreach (var b in f.Buildings)
            {
                if ((++n & 511) == 0) yield return null;
                if (b.Polygon == null || b.Polygon.Count < 3 || !In(P(b.Polygon[0]), 100)) continue;
                if (seenHouses.Add((b.Id, b.Polygon[0].E))) houses.Add(HouseOf(b, pool.Count > 0 ? pool.Pop() : new House()));
            }
            yield return null;
            foreach (var x in f.Fences) if (Near(x.Points, 5)) AddLine(x.Points, 0.1);
            foreach (var x in f.PowerLines) if (x.Points != null) foreach (var p in x.Points) if (In(P(p), 5)) obstacles.Add(new double3(p.E, p.N, 1.5));
            foreach (var x in f.Areas) if (x.Kind == "cemetery" && x.Rings.Count > 0 && Near(x.Rings[0], 0)) closed.Add(x.Rings[0]);
            foreach (var x in f.Sports) if (!x.Line && x.Leisure != "stadium" && Near(x.Outer, 0)) closed.Add(x.Outer);
            foreach (var x in f.Sights) if (x.Kind == SightKind.BusStop && x.Points.Count > 0 && In(P(x.Points[0]), 25)) stops.Add(new double3(x.Points[0].E, x.Points[0].N, 20));
            foreach (var x in f.Shops) if (x.Kind != ShopKind.Shop && In(P(x.Pos), 20)) obstacles.Add(new double3(x.Pos.E, x.Pos.N, x.Kind == ShopKind.Fuel ? 14 : 3));
            foreach (var x in f.Waterways) if (!x.Culvert && Near(x.Points, 5)) AddLine(x.Points, math.max(0.5, x.Width * 0.5) + 0.7);
        }

        IEnumerator GatherWays(RoadGraphData w)
        {
            foreach (var x in w.Paths) if (Near(x.Nodes, 5)) AddLine(x.Nodes, 1.5);
            foreach (var x in w.Rails) if (Near(x.Nodes, 5)) AddLine(x.Nodes, 2.5);
            yield return null;
            foreach (var a in w.Areas)
            {
                if (a.Outer == null || a.Outer.Count < 4 || !Near(a.Outer, 45) || !seen.Add(a.Id)) continue;
                if (a.Kind == "parking") lots.Add((a, P(a.Outer[0]))); else if (Near(a.Outer, 0)) closed.Add(a.Outer);
            }
        }

        /// <summary>A building's middle and its box along its longest wall.</summary>
        static House HouseOf(Building b, House h)
        {
            var r = b.Polygon; double best = 0; h.B = b; h.U = new double2(0, 1);
            for (int i = 0; i < r.Count; i++) { var e = P(r[(i + 1) % r.Count]) - P(r[i]); double l = math.lengthsq(e); if (l > best) { best = l; h.U = e / math.sqrt(l); } }
            var v = Right(h.U); double u0 = double.MaxValue, v0 = u0, u1 = double.MinValue, v1 = u1; var o = P(r[0]);
            foreach (var q in r) { var d = P(q) - o; double a = math.dot(d, h.U), c = math.dot(d, v); u0 = math.min(u0, a); u1 = math.max(u1, a); v0 = math.min(v0, c); v1 = math.max(v1, c); }
            h.C = o + h.U * ((u0 + u1) * 0.5) + v * ((v0 + v1) * 0.5); h.HL = (u1 - u0) * 0.5; h.HW = (v1 - v0) * 0.5;
            h.Area = (float)(4 * h.HL * h.HW);
            h.Kind = HouseStyles.KindFor(b.Tags, Buildings.FamilyFor(b.Tags, (float)(2 * h.HL), (float)(2 * h.HW)), h.Area, 0);
            h.Barn = FarmPlanner.IsFarmBuilding(b, out _);
            h.Shop = b.Tags.ContainsKey(ShopParse.ShopTag);
            h.Small = h.Kind == HouseKind.Shed || h.Kind == HouseKind.Barn || h.Area < 35f || Landmarks.Hidden('w', b.Id);   // a ruin's walls are nobody's home
            return h;
        }

        // ---- by the houses --------------------------------------------------------------------------------------------

        static bool Home(HouseKind k) => k == HouseKind.Detached || k == HouseKind.Terraced || k == HouseKind.Farmhouse || k == HouseKind.SmallApartments || k == HouseKind.LargeApartments;

        IEnumerator AtHouse(House h)
        {
            ulong seed = (ulong)h.B.Id * 0x9E3779B97F4A7C15UL ^ 0x7061726BUL;
            ParkedKind kind; int want = 1;
            bool barn = false;
            if (h.Kind == HouseKind.Detached || h.Kind == HouseKind.Farmhouse)
                foreach (var o in houses) if (o.Barn && o.Area > 60f && math.distancesq(o.C, h.C) < 80 * 80) { barn = true; break; }
            if (h.Shop || h.Kind == HouseKind.Commercial) { kind = ParkedKind.Shop; want = 1 + (int)(VehicleSheet.Draw(seed, 20) * 3f); }
            else if (h.Kind == HouseKind.Church) { if (h.Area < 60f) yield break; kind = ParkedKind.Church; want = 3; }
            else if (h.Kind == HouseKind.Cabin) kind = ParkedKind.Cabin;
            else if (barn || h.Kind == HouseKind.Farmhouse) { kind = ParkedKind.Farm; want = 2; }
            else if (h.Kind == HouseKind.Detached) { kind = ParkedKind.House; want = 2; }
            else { kind = ParkedKind.Row; want = math.clamp((int)(h.HL * 2 / 8.0), 1, 4); }
            if (kind == ParkedKind.Row || kind == ParkedKind.Shop || kind == ParkedKind.Church)
                foreach (var (a, _) in lots) if (Reaches(a.Outer, h.C, h.HL + 45)) yield break;   // they park there
            // The car road the house stands by, on its own level.
            if (!map.Roads.Nearest(U(h.C), kind == ParkedKind.Cabin || kind == ParkedKind.Farm ? 90 + h.HL : 45 + h.HL, RoadLayer.Ground, out var road)) { Refused[(int)kind, (int)Why.Road]++; yield break; }
            // Every place at its walls: alongside a wall, or with the nose to it; the nearest to the road first.
            tries.Clear();
            var v = Right(h.U);
            int type = ParkedRules.TypeOf(seed, kind); float gap = 1.1f;
            for (int side = 0; side < 4; side++)
            {
                var n = side == 0 ? h.U : side == 1 ? -h.U : side == 2 ? v : -v; var t = Right(n);
                double deep = side < 2 ? h.HL : h.HW, wide = side < 2 ? h.HW : h.HL;
                for (int k = -2; k <= 2; k++)
                {
                    Try(h.C + n * (deep + gap + 1.0) + t * (wide * 0.5 * k), t, 0);
                    Try(h.C + n * (deep + gap + 2.4) + t * (wide * 0.5 * k), VehicleSheet.Draw(seed, 30u + (uint)side) < 0.6f ? -n : n, 1.5);
                }
            }
            void Try(double2 p, double2 f, double worse) => tries.Add((math.distance(p, road.Point) + worse + 3.0 * VehicleSheet.Draw(seed, 40u + (uint)tries.Count), p, f));
            tries.Sort((x, y) => x.score.CompareTo(y.score));
            int put = 0;
            for (int i = 0; i < tries.Count && i < 24 && put < want; i++)
            {
                if (i % 4 == 3) yield return null;
                if (kind == ParkedKind.Row || kind == ParkedKind.Shop || kind == ParkedKind.Church)   // on the street's side: not in a closed courtyard
                    if (Behind(road.Point, tries[i].p)) { Refused[(int)kind, (int)Why.Behind]++; continue; }
                ulong own = seed + (ulong)put * 0xD6E8FEB86659FD93UL;
                if (put > 0) type = ParkedRules.TypeOf(own, kind);
                if (put > 0 && kind == ParkedKind.House && VehicleSheet.Draw(seed, 21) > 0.7f) break;   // one-car homes
                var f = tries[i].f; if (VehicleSheet.Draw(own, 22) < 0.5f) f = -f;
                if (Put(tries[i].p, f, put > 0 && (kind == ParkedKind.House || kind == ParkedKind.Farm) ? ParkedKind.SecondCar : kind, type, own, 0, float.NaN, road.RoadY)) { put++; drives.Add(road.Point); }
            }
        }

        /// <summary>A building stands between the road and a place.</summary>
        bool Behind(double2 from, double2 to)
        {
            var way = to - from; double len = math.length(way), far; if (len < 1) return false;
            var mid = (from + to) * 0.5; way /= len;
            foreach (var h in houses) { far = h.HL + h.HW + len * 0.5; if (math.distancesq(h.C, mid) < far * far && Meets(mid, way, len * 0.5 - 0.5, 0.1, h.B.Polygon, false)) return true; }
            return false;
        }

        static bool Reaches(List<Utm33> ring, double2 p, double r)
        {
            foreach (var q in ring) if (math.distancesq(P(q), p) < r * r) return true;
            return Inside(p, ring);
        }

        // ---- car parks ------------------------------------------------------------------------------------------------

        IEnumerator OnLot(RoadArea a, double2 _, int most)
        {
            if (!Near(a.Outer, 0) || output.Count >= most) yield break;
            // Whose it is: the houses about.
            float homes = 0, work = 0; int near = 0; double2 c = 0; foreach (var q in a.Outer) c += P(q) / a.Outer.Count;
            foreach (var h in houses)
            {
                if (h.Small || !Reaches(a.Outer, h.C, h.HL + 40)) continue;
                near++; if (Home(h.Kind) && !h.Shop) homes += h.Area; else work += h.Area;
            }
            var kind = near == 0 ? ParkedKind.LotTrail : work > homes ? ParkedKind.LotWork : ParkedKind.LotHome;
            // Rows from its longest side.
            var r = a.Outer; double best = 0; double2 e = new double2(1, 0), o = P(r[0]);
            for (int i = 0; i < r.Count; i++) { var d = P(r[(i + 1) % r.Count]) - P(r[i]); double l = math.lengthsq(d); if (l > best) { best = l; e = d / math.sqrt(l); o = P(r[i]); } }
            var n = Right(e); double deep = 0, back = 0;
            foreach (var q in r) { double d = math.dot(P(q) - o, n); deep = math.max(deep, d); back = math.min(back, d); }
            if (-back > deep) { n = -n; deep = -back; }
            // A strip beside a street (parking=street_side): one behind the other.
            bool strip = deep >= 1.9 && deep < StallL + 0.2; float along = strip ? 6.2f : StallW;
            // The cell's box along the rows.
            double s0 = double.MaxValue, s1 = double.MinValue;
            for (int k = 0; k < 4; k++) { double s = math.dot(new double2((k & 1) == 0 ? lo.x : hi.x, (k & 2) == 0 ? lo.y : hi.y) - o, e); s0 = math.min(s0, s); s1 = math.max(s1, s); }
            int row = 0;
            for (double d = strip ? deep * 0.5 - StallL * 0.5 : 0.3; strip ? row == 0 : d + StallL <= deep + 0.1; row++, d += row % 2 == 1 ? StallL + AisleM : StallL)
            {
                for (int i = (int)math.floor(s0 / along); i <= (int)math.ceil(s1 / along); i++)
                {
                    var p = o + e * ((i + 0.5) * along) + n * (d + StallL * 0.5);
                    if (!In(p, 0)) continue;
                    if (output.Count >= most) yield break;
                    ulong seed = ((ulong)a.Id * 0x9E3779B97F4A7C15UL ^ (ulong)(row * 8192 + i + 4096)) * 0xC2B2AE3D27D4EB4FUL;
                    var f = VehicleSheet.Draw(seed, 22) < 0.7f ? -n : n; if (row % 2 == 1) f = -f; if (strip) f = Right(f);
                    if (!InLot(a, p, f, strip ? 0.9 : 1.0, strip ? 2.6 : StallL * 0.5)) { Refused[(int)kind, (int)Why.Lot]++; continue; }
                    Put(p + e * (0.2 * (VehicleSheet.Draw(seed, 23) - 0.5f)), f, kind, ParkedRules.TypeOf(seed, kind, StallL - 0.05f), seed, 0, float.NaN, float.NaN, strip);
                    if ((i & 7) == 0) yield return null;
                }
                yield return null;
            }
        }

        static bool InLot(RoadArea a, double2 p, double2 f, double hw, double hl)
        {
            var t = Right(f);
            for (int k = 0; k < 4; k++)
            {
                var q = p + f * ((k & 1) == 0 ? -hl : hl) + t * ((k & 2) == 0 ? -hw : hw);
                if (!Inside(q, a.Outer)) return false;
                if (a.Holes != null) foreach (var h in a.Holes) if (Inside(q, h)) return false;
            }
            return true;
        }

        // ---- along the streets ----------------------------------------------------------------------------------------

        /// <summary>How many of a street's slots have a car of their own, by the houses about: a few by the villas, most of them among blocks; none in the open country.</summary>
        float Density(double2 p)
        {
            int homes = 0, blocks = 0; bool tall = false;
            foreach (var h in houses)
            {
                if (h.Small || h.Kind == HouseKind.Cabin || math.distancesq(h.C, p) > 70 * 70) continue;
                homes++; if (h.Kind == HouseKind.SmallApartments || h.Kind == HouseKind.Terraced) blocks++; if (h.Kind == HouseKind.LargeApartments) tall = true;
            }
            return homes < 4 ? 0f : tall || blocks >= 5 ? 0.6f : blocks >= 2 ? 0.35f : homes >= 10 ? 0.15f : 0.08f;
        }

        IEnumerator AlongStreet(RoadWay w, int most)
        {
            if (map.Roads.WayOneway(w.Id) != 0 && w.Tag("junction") == "roundabout" || RoadGraph.AccessOf(w.Tags) != RoadAccess.Public) yield break;
            ulong way = (ulong)w.Id * 0x9E3779B97F4A7C15UL ^ 0x73747265UL;
            int side = VehicleSheet.Draw(way, 1) < 0.5f ? 1 : -1;
            double at = 0, next = SlotM * 0.5; int slot = 0;
            for (int i = 1; i < w.Nodes.Count; i++)
            {
                double2 a = P(w.Nodes[i - 1]), ab = P(w.Nodes[i]) - a; double len = math.length(ab);
                for (; next <= at + len; next += SlotM, slot++)
                {
                    var c = a + ab * ((next - at) / len);
                    if (!In(c, 8)) continue;
                    if (output.Count >= most) yield break;
                    for (int k = 0; k < 2; k++)
                    {
                        ulong seed = (way ^ (ulong)(slot * 2 + k)) * 0xC2B2AE3D27D4EB4FUL;
                        float u = VehicleSheet.Draw(seed, 24);
                        if (u >= (k == 0 ? 0.6f : 0.12f) || u >= Density(c) * (k == 0 ? 1f : 0.2f)) continue;
                        AtKerb(w, c, k == 0 ? side : -side, seed);
                        yield return null;
                    }
                }
                at += len;
            }
        }

        /// <summary>A car beside the street at a point of its line, parallel to it, on its shoulder or half on the carriageway where that is wide enough.</summary>
        void AtKerb(RoadWay w, double2 c, int side, ulong seed)
        {
            var g = map.Roads;
            if (!g.Nearest(U(c), 6, RoadLayer.Ground, out var hit) || hit.Id != w.Id || hit.Tunnel || hit.Bridge) { Refused[(int)ParkedKind.Street, (int)Why.Road]++; return; }
            int type = ParkedRules.TypeOf(seed, ParkedKind.Street); var t = VehicleSheet.All[type];
            int oneway = g.WayOneway(w.Id); int lanes = 1;
            if (int.TryParse(w.Tag("lanes"), out int tagged) && tagged > 0) lanes = math.clamp(oneway != 0 ? tagged : tagged / 2, 1, 4);
            float half = hit.Half, over = ParkedRules.Intrusion(half, (oneway != 0 ? 2f * half : half) / lanes);
            if (over < 0f) { Refused[(int)ParkedKind.Street, (int)Why.Road]++; return; }
            double2 dir = hit.Tangent, n = Right(dir) * side;
            var p = hit.Point + n * (half - over + (over > 0f ? 0f : 0.35f) + t.Width * 0.5f + 0.02f * VehicleSheet.Draw(seed, 25));
            // Not in a bend: the line the same way a car's length either side.
            for (int k = -1; k <= 1; k += 2)
                if (!g.Nearest(U(hit.Point + dir * (k * 11.0)), 5, RoadLayer.Ground, out var on) || math.abs(math.dot(on.Tangent, dir)) < 0.985) { Refused[(int)ParkedKind.Street, (int)Why.Bend]++; return; }
            foreach (var d in drives) if (math.distancesq(d, hit.Point) < 25.0) { Refused[(int)ParkedKind.Street, (int)Why.Drive]++; return; }
            foreach (var s in stops) if (math.distancesq(s.xy, p) < s.z * s.z) { Refused[(int)ParkedKind.Street, (int)Why.Stop]++; return; }
            // On the right the way the traffic goes; on the left often against it (allowed on a small street).
            var f = side > 0 == (oneway >= 0) ? dir : -dir; if (oneway == 0 && VehicleSheet.Draw(seed, 26) < 0.2f) f = -f;
            Put(p, f, ParkedKind.Street, type, seed, w.Id, hit.RoadY + RoadConstants.RoadLift, float.NaN);
        }

        /// <summary>A car by the mouth of a forest or farm track, away from houses: somebody is out walking.</summary>
        void AtGate(RoadWay w)
        {
            ulong seed = (ulong)w.Id * 0x9E3779B97F4A7C15UL ^ 0x67617465UL;
            if (VehicleSheet.Draw(seed, 27) > 0.4f || w.Nodes.Count < 2) return;
            for (int end = 0; end < 2; end++)
            {
                int i = end == 0 ? 0 : w.Nodes.Count - 1, step = end == 0 ? 1 : -1;
                if (!map.Roads.Nearest(w.Nodes[i], 3, RoadLayer.Ground, w.Id, out var road)) continue;
                string onto = map.Roads.KindOf(road.Id);
                if (onto == null || onto == "track" || onto == "service") continue;
                double left = 14 + 8 * VehicleSheet.Draw(seed, 28);
                for (; i + step >= 0 && i + step < w.Nodes.Count; i += step)
                {
                    double2 a = P(w.Nodes[i]), ab = P(w.Nodes[i + step]) - a; double len = math.length(ab);
                    if (left > len) { left -= len; continue; }
                    if (len < 0.1 || !map.Roads.Nearest(U(a + ab * (left / len)), 6, RoadLayer.Ground, out var hit) || hit.Id != w.Id) return;
                    foreach (var h in houses) if (!h.Small && math.distancesq(h.C, hit.Point) < 70 * 70) return;
                    int type = ParkedRules.TypeOf(seed, ParkedKind.Gate);
                    var n = Right(hit.Tangent) * (VehicleSheet.Draw(seed, 29) < 0.5f ? 1 : -1);
                    if (Put(hit.Point + n * (RoadConstants.FlatHalf(hit.Half) + 0.3 + VehicleSheet.All[type].Width * 0.5f), hit.Tangent, ParkedKind.Gate, type, seed, w.Id, float.NaN, hit.RoadY)) return;
                    break;
                }
            }
        }

        // ---- a place is free ------------------------------------------------------------------------------------------

        bool Put(double2 p, double2 f, ParkedKind kind, int type, ulong seed, long way, float level, float roadY, bool strip = false)
        {
            var why = Check(p, f, kind, VehicleSheet.All[type], way, roadY, strip);
            Refused[(int)kind, (int)why]++;
            if (why != Why.None) return false;
            // A parked car is not laid out with a ruler: a degree or two, less in the street.
            float yaw = (float)math.atan2(f.x, f.y) + (VehicleSheet.Draw(seed, 31) - 0.5f) * (kind == ParkedKind.Street ? 0.015f : 0.05f);
            output.Add(new ParkedSpot { P = p, Yaw = yaw, Seed = seed, Kind = kind, Type = (byte)type, Level = level });
            return true;
        }

        static bool IsLot(ParkedKind k) => k == ParkedKind.LotHome || k == ParkedKind.LotWork || k == ParkedKind.LotTrail;

        Why Check(double2 p, double2 f, ParkedKind kind, VehicleType t, long way, float roadY, bool strip)
        {
            double hl = t.Length * 0.5, hw = t.Width * 0.5; var r = Right(f); bool lot = IsLot(kind), street = kind == ParkedKind.Street;
            double2 reach = math.abs(f) * (hl + 0.3) + math.abs(r) * (hw + 0.3);
            if (!math.all(p - reach >= lo) || !math.all(p + reach <= hi)) return Why.Cell;
            foreach (var o in output)
            {
                if (math.distancesq(o.P, p) > 64.0) continue;
                var v = o.Vehicle;
                if (Obb.Overlap(o.P, o.Forward, v.Length * 0.5f + 0.25f, v.Width * 0.5f + 0.15f, p, f, (float)hl, (float)hw, out _)) return Why.Car;
            }
            double room = lot ? 0.3 : street ? 0.2 : 0.5;
            foreach (var h in houses)
            {
                double far = h.HL + h.HW + hl + 1; if (math.distancesq(h.C, p) > far * far) continue;
                if (Meets(p, f, hl + room, hw + room, h.B.Polygon, true)) return Why.House;
            }
            foreach (var l in lines) if (SegmentIn(l.A, l.B, p, f, hl + l.Half + 0.3, hw + l.Half + 0.3)) return Why.Line;
            foreach (var c in closed) if (Meets(p, f, hl + 0.3, hw + 0.3, c, true)) return Why.Closed;
            foreach (var o in obstacles)
            {
                var d = o.xy - p; double a = math.max(0, math.abs(math.dot(d, f)) - hl), c = math.max(0, math.abs(math.dot(d, r)) - hw), clear = o.z + 0.45;
                if (a * a + c * c < clear * clear) return Why.Obstacle;
            }
            // Decks and tubes near: not under a bridge, not over a mouth.
            var g = map.Roads; var u = U(p);
            if (g.BridgeSegmentCount > 0 && g.Nearest(u, 20, RoadLayer.Deck, out var deck) && deck.Distance < RoadConstants.DeckHalf(deck.Half) + 5) return Why.Deck;
            float ground = map.PlanGround(p);
            if (float.IsNaN(ground)) return Why.Ground;
            if (g.TunnelSegmentCount > 0 && g.Nearest(u, 25, RoadLayer.Tunnel, out var tube) && tube.Distance < tube.TubeHalf + 5 && math.abs(tube.RoadY - ground) < 9) return Why.Deck;
            // The roads: on a car park off the drawn aisles, in a yard behind the shoulder and the snowbank, by the street clear of every other road's mouth.
            for (int k = 0; k < 9; k++)   // its middle, corners, sides, nose and tail
            {
                var q = k == 0 ? p : k < 5 ? p + f * ((k & 1) == 0 ? -hl : hl) + r * ((k - 1 & 2) == 0 ? -hw : hw) : k < 7 ? p + r * (k == 5 ? -hw : hw) : p + f * (k == 7 ? -hl : hl);
                if (!lot && g.JunctionSurfaceAt(U(q), out _, out _)) return Why.Junction;
                if (street ? !g.Nearest(U(q), 16, RoadLayer.Ground, way, out var hit) : !g.Nearest(U(q), 20, RoadLayer.Ground, out hit)) { if (k == 0 && !street) break; continue; }
                if (street)
                {
                    // The same street going on under another id meets it end to end: no junction.
                    var d = q - hit.Point; double l = math.length(d);
                    bool on = l > 0.5 && math.abs(math.dot(d, hit.Tangent)) > 0.8 * l && math.abs(math.dot(f, hit.Tangent)) > 0.97;
                    if (hit.Distance < hit.Half + JunctionClear && !on) return Why.Junction;
                    if (k == 0 && g.JunctionSurfaceAt(U(p + f * (hl + 4)), out _, out _) | g.JunctionSurfaceAt(U(p - f * (hl + 4)), out _, out _)) return Why.Junction;
                }
                else
                {
                    double clear = Clear(hit);
                    if (hit.Distance < clear) return Why.Road;
                    // Past a road's end a wider road further off answers first (RoadGraph.Nearest): that end too.
                    bool two = g.Nearest(U(q), 10, RoadLayer.Ground, hit.Id, out var next);
                    if (two && next.Distance < Clear(next)) return Why.Road;
                    if (k == 0 && hit.Distance > clear + hl + hw && !(two && next.Distance < Clear(next) + hl + hw)) break;   // no corner can reach one
                }
            }
            double Clear(in RoadHit h) => lot ? h.Half + 0.5 : h.Flat + (RoadsideWinter.WantsBank(g.KindOf(h.Id)) ? YardClear : kind == ParkedKind.Gate && h.Id == way ? 0.15 : 0.6);
            if (map.Farmed(p)) return Why.Farmed;
            if (lot && !strip && !map.LotDrawn(p)) return Why.Lot;   // a strip lies on the street's own level band, drawn or not
            for (int k = 0; k < 5; k++) if (!map.Dry(k == 0 ? p : p + f * ((k & 1) == 0 ? -hl : hl) + r * (k < 3 ? -hw : hw))) return Why.Water;
            if (map.InHouse(p, f, (float)hl + 0.15f, (float)hw + 0.15f)) return Why.House;
            if (street) return Why.None;   // the road's own graded band; ParkedCars.Seat looks at the drawn ground
            double axle = t.Wheelbase * 0.5;
            float a0 = map.PlanGround(p - f * axle), a1 = map.PlanGround(p + f * axle), b0 = map.PlanGround(p - r * 0.8), b1 = map.PlanGround(p + r * 0.8);
            if (float.IsNaN(a0 + a1 + b0 + b1)) return Why.Ground;
            if (math.abs(a1 - a0) > MaxPitch * t.Wheelbase || math.abs(b1 - b0) > MaxRoll * 1.6f) return Why.Slope;
            // A house on a bank over the road: no way up for a car.
            if (!float.IsNaN(roadY) && g.Nearest(u, 80, RoadLayer.Ground, out var by) && math.abs(ground - by.RoadY) > 0.6 + 0.2 * by.Distance) return Why.Slope;
            return Why.None;
        }

        // ---- plane geometry -------------------------------------------------------------------------------------------

        /// <summary>A box (middle, unit forward, half length, half width) meets a ring: an edge through it, or its middle inside.</summary>
        public static bool Meets(double2 p, double2 f, double hl, double hw, List<Utm33> ring, bool filled)
        {
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++) if (SegmentIn(P(ring[j]), P(ring[i]), p, f, hl, hw)) return true;
            return filled && Inside(p, ring);
        }

        public static bool SegmentIn(double2 a, double2 b, double2 p, double2 f, double hl, double hw)
        {
            var r = Right(f); a -= p; b -= p;
            double ax = math.dot(a, f), ay = math.dot(a, r), dx = math.dot(b, f) - ax, dy = math.dot(b, r) - ay, t0 = 0, t1 = 1;
            return Clip(-dx, ax + hl) && Clip(dx, hl - ax) && Clip(-dy, ay + hw) && Clip(dy, hw - ay);
            bool Clip(double q, double c)
            {
                if (math.abs(q) < 1e-12) return c >= 0;
                double t = c / q;
                if (q < 0) { if (t > t1) return false; if (t > t0) t0 = t; } else { if (t < t0) return false; if (t < t1) t1 = t; }
                return true;
            }
        }

        public static bool Inside(double2 p, List<Utm33> ring)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var a = ring[i]; var b = ring[j];
                if (a.N > p.y != b.N > p.y && p.x < (b.E - a.E) * (p.y - a.N) / (b.N - a.N) + a.E) inside = !inside;
            }
            return inside;
        }
    }
}
