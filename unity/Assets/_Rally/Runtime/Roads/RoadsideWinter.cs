using System;
using System.Collections.Generic;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Roads
{
    /// <summary>A snow pole (brøytestikk) beside a road: its foot (EPSG:25833), the graded road height there, visible height (m), lean (radians)
    /// and the lean's direction.</summary>
    public struct SnowPole
    {
        public double2 P;
        public float RoadY, Height, Lean, LeanDir;
        /// <summary>A street (residential, living street) or a road under 60 km/h: no pole near a street light there (a lit street). Lit rural
        /// roads at 60 km/h and more keep their poles (owner 2026-12-12: poles wherever there is snow on the road).</summary>
        public bool LitCheck;
    }

    /// <summary>
    /// A station of the plowed snowbank (brøytekant) along a road, kept per tile until the bank is built near the car: the centre line
    /// point local to the tile's corner, the left unit normal, the graded carriageway height, the carriageway half width, the cross slope
    /// (<see cref="RoadSample.Bank"/>), the bank's full height (m) and whether a new run starts here (a gap before it).
    /// </summary>
    public struct BankPoint
    {
        public float2 P, Left;
        public float Y, Half, Bank, Base;
        public bool Start, Main;
    }

    /// <summary>
    /// Winter road furniture by Norwegian practice (tasks/plan_20261212_roadlook.md): snow poles (brøytestikker) on both sides of rural
    /// and mountain roads in their season, and the plowed snowbanks (brøytekanter) along the road edges. Pure: positions follow the
    /// road's own geometry and a hash of the OSM way, so a pole or a lump of the bank stands in the same place on every visit and in
    /// every tile layout (a lattice on the way's S, owned by the tile its foot is in).
    /// </summary>
    public static class RoadsideWinter
    {
        /// <summary>
        /// The pole lattice along the way (m). Statens vegvesen håndbok R610 (2014) §5.3 "Brøytestikk": in pairs (both sides), up to about
        /// 50 m apart on straights and up to about 25 m in horizontal curves of radius under 300 m and at sharp crests — so lowland
        /// straights keep every other lattice pole (50 m), bends all (25 m); mountain roads keep all too (R610 asks for their own
        /// instruction; the game's choice, as the owner's ~40 m lies between).
        /// </summary>
        public const float PoleStep = 25f;
        /// <summary>The foot stands this far beyond the flat band's edge (the gravel shoulder's outer edge, R610 §5.3: along the road edge,
        /// so close in that one can normally drive out to the poles), jittered by ±<see cref="PoleJitter"/>.</summary>
        public const float PoleOut = 0.1f, PoleJitter = 0.1f;
        /// <summary>No pole within this many metres (along the way) of a node another way shares: a junction or a driveway's mouth.</summary>
        public const float JunctionClear = 6f;   // the junction's drawn surface (mouth, fillets) is kept clear by the layer's on-another-road check
        /// <summary>Heading change (radians) over ±25 m that counts as a bend (every lattice pole kept): a radius under 300 m (R610 §5.3), 50 m / 300 m.</summary>
        public const float BendTurn = 50f / 300f;
        /// <summary>Pole height (m above the ground) in the lowland and in the mountains (from ~250 m under the tree line to it).</summary>
        public const float LowPole = 2.0f, MountainPole = 3.5f, MountainBelowTreeLine = 250f;
        /// <summary>A public road (trunk … unclassified) gets poles above this limit (town centres' 30 / 40 zones do not; lit streets are left out by
        /// their street lights); a residential street only from <see cref="RuralKmh"/> (a rural residential road).</summary>
        public const int TownKmh = 40, RuralKmh = 60;
        /// <summary>Bank stations: a new one after this many metres or this heading change (radians); a gap within <see cref="BankClear"/> of a junction node.</summary>
        public const float BankStep = 5f, BankTurn = 0.1f, BankClear = 9f;
        /// <summary>Full bank height (m): main roads (trunk, primary, secondary, a two-lane tertiary) and the others.</summary>
        public const float MainBank = 0.9f, MinorBank = 0.6f;

        static readonly HashSet<string> PoleKinds = new HashSet<string> { "trunk", "primary", "secondary", "tertiary", "unclassified", "trunk_link", "primary_link", "secondary_link", "tertiary_link" };
        static readonly HashSet<string> NoBankKinds = new HashSet<string> { "service", "track", "pedestrian", "footway", "cycleway", "path", "bridleway", "steps", "raceway", "busway", "construction", "proposed" };

        /// <summary>
        /// Whether the poles stand at this date and place. R610 §5.3: put up between 1 and 30 September, gone before 1 May; the game puts
        /// them up on 15 September and takes them in after 30 April, and north of 65° N or from 700 m (where the snow lies into May)
        /// after 31 May.
        /// </summary>
        public static bool PoleSeason(DateTime date, double lat, float height)
        {
            var d = date.Date;
            var down = new DateTime(d.Year, 4, 30).AddDays(lat >= 65.0 || height >= 700f ? 31 : 0);
            return d >= new DateTime(d.Year, 9, 15) || d <= down;
        }

        /// <summary>Snow poles on this road: every public road from trunk to unclassified above <see cref="TownKmh"/>, a residential road from
        /// <see cref="RuralKmh"/>; never motorways, service roads, tracks, paths or roundabout rings.</summary>
        public static bool WantsPoles(string kind, int kmh, bool roundabout)
            => !roundabout && kind != null && (PoleKinds.Contains(kind) ? kmh > TownKmh : kind == "residential" && kmh >= RuralKmh);

        /// <summary>Whether a street light keeps poles away on this road: streets (residential, living street) and roads under <see cref="RuralKmh"/>.</summary>
        public static bool LitCheck(string kind, int kmh) => kind == "residential" || kind == "living_street" || kmh < RuralKmh;

        /// <summary>A snowbank along this road: every plowed public road and street (not service roads, tracks, paths or pedestrian streets).</summary>
        public static bool WantsBank(string kind) => kind != null && !NoBankKinds.Contains(kind);

        /// <summary>0 in the lowland … 1 in the mountains (the tree line and up), from <see cref="MountainBelowTreeLine"/> under it.</summary>
        public static float Mountain(float y, float treeLine)
            => float.IsInfinity(treeLine) || float.IsNaN(treeLine) ? 0f : math.saturate((y - (treeLine - MountainBelowTreeLine)) / MountainBelowTreeLine);

        /// <summary>A hash 0..1 of a way, an index and a salt (the same on every visit).</summary>
        public static float Rand(long way, long k, uint salt)
            => (ScatterJob.Hash3(new uint3((uint)way ^ (uint)(way >> 32), (uint)k ^ (uint)(k >> 32), salt)) & 0xFFFFFF) / 16777216f;

        static double2 Dir(in RoadSample a, in RoadSample b) => math.normalizesafe(b.P - a.P, new double2(1, 0));

        /// <summary>The direction of the run at S (the segment containing it), samples searched from <paramref name="i"/>.</summary>
        static double2 DirAt(List<RoadSample> sm, float s)
        {
            int lo = 0, hi = sm.Count - 1;
            while (hi - lo > 1) { int m = (lo + hi) >> 1; if (sm[m].S <= s) lo = m; else hi = m; }
            return Dir(sm[lo], sm[hi]);
        }

        /// <summary>
        /// The poles of <paramref name="lines"/> whose foot lies in <paramref name="own"/> into <paramref name="output"/>. The limit is the
        /// line's (OSM maxspeed), else <paramref name="zoneKmh"/> (NVDB's zone) at the run, else the class default.
        /// <paramref name="treeLine"/> (m) makes them taller and denser in the mountains.
        /// </summary>
        public static void Poles(List<RoadPolyline> lines, Bounds25833 own, Func<double2, int> zoneKmh, float treeLine, List<SnowPole> output)
            => Poles(lines, own, zoneKmh, treeLine, output, out _);

        /// <summary>What <see cref="Poles(List{RoadPolyline}, Bounds25833, Func{double2, int}, float, List{SnowPole}, out PoleStats)"/> saw (the roadside log line).</summary>
        public struct PoleStats { public int Lines, Lattice, OnStructure, AtNode, Thinned, OutsideTile; public float Metres; }

        public static void Poles(List<RoadPolyline> lines, Bounds25833 own, Func<double2, int> zoneKmh, float treeLine, List<SnowPole> output, out PoleStats stats)
        {
            stats = default;
            foreach (var line in lines)
            {
                var sm = line.Samples;
                if (sm == null || sm.Count < 2) continue;
                int kmh = line.Kmh > 0 ? line.Kmh : zoneKmh != null ? zoneKmh(sm[sm.Count / 2].P) : 0;
                if (kmh <= 0) kmh = RoadMarkings.DefaultKmh(line.Kind);
                if (!WantsPoles(line.Kind, kmh, line.Roundabout)) continue;
                stats.Lines++; stats.Metres += sm[sm.Count - 1].S - sm[0].S;
                float off = RoadConstants.FlatHalf(line.Lanes.Half) + PoleOut;
                bool litCheck = LitCheck(line.Kind, kmh);
                float phase = Rand(line.Id, 0, 11) * PoleStep;
                long k0 = (long)math.ceil((sm[0].S - phase) / PoleStep), k1 = (long)math.floor((sm[sm.Count - 1].S - phase) / PoleStep);
                int i = 0;
                for (long k = k0; k <= k1; k++)
                {
                    float s = phase + k * PoleStep;
                    while (i + 2 < sm.Count && sm[i + 1].S < s) i++;
                    var a = sm[i]; var b = sm[i + 1];
                    stats.Lattice++;
                    if (a.Bridge || b.Bridge || a.Tunnel || b.Tunnel || a.Gallery || b.Gallery || a.Covered || b.Covered) { stats.OnStructure++; continue; }
                    if (NearNode(line, s, JunctionClear)) { stats.AtNode++; continue; }
                    float t = b.S > a.S ? math.saturate((s - a.S) / (b.S - a.S)) : 0f;
                    double2 p = math.lerp(a.P, b.P, t), dir = Dir(a, b), left = new double2(-dir.y, dir.x);
                    float y = math.lerp(a.RoadY, b.RoadY, t), mountain = Mountain(y, treeLine);
                    bool bend = math.abs(Turn(DirAt(sm, s - PoleStep), DirAt(sm, s + PoleStep))) > BendTurn;
                    if ((k & 1) != 0 && !bend && mountain < 0.5f) { stats.Thinned++; continue; }
                    for (int side = -1; side <= 1; side += 2)
                    {
                        uint salt = side < 0 ? 20u : 30u;
                        double along = (Rand(line.Id, k, salt) - 0.5) * 1.5, across = off + (Rand(line.Id, k, salt + 1) - 0.5) * 2 * PoleJitter;
                        var foot = p + dir * along + left * (side * across);
                        if (!own.Contains(new Utm33(foot.x, foot.y))) { stats.OutsideTile++; continue; }
                        output.Add(new SnowPole
                        {
                            P = foot, RoadY = y, LitCheck = litCheck,
                            Height = math.lerp(LowPole, MountainPole, mountain) + (Rand(line.Id, k, salt + 2) - 0.5f) * 0.2f,
                            Lean = Rand(line.Id, k, salt + 3) * 0.06f,
                            LeanDir = Rand(line.Id, k, salt + 4) * 6.2831853f,
                        });
                    }
                }
            }
        }

        /// <summary>Signed heading change from <paramref name="a"/> to <paramref name="b"/> (radians).</summary>
        static float Turn(double2 a, double2 b) => (float)math.atan2(a.x * b.y - a.y * b.x, math.dot(a, b));

        static bool NearNode(RoadPolyline line, float s, float clear)
        {
            if (line.Nodes == null) return false;
            foreach (var (_, ns) in line.Nodes) if (math.abs(ns - s) < clear) return true;
            return false;
        }

        /// <summary>
        /// The bank stations of <paramref name="lines"/> near <paramref name="own"/> (a sample counts when it or a neighbour lies inside,
        /// so the banks of two tiles meet), local to <paramref name="origin"/>, into <paramref name="output"/>. A run breaks at bridges,
        /// tunnels and galleries, where the road lies on another one, within <see cref="BankClear"/> of a junction or driveway node and
        /// at the tile's edge; inside a run a station is kept every <see cref="BankStep"/> m or <see cref="BankTurn"/> of turn.
        /// </summary>
        public static void Banks(List<RoadPolyline> lines, Bounds25833 own, Utm33 origin, List<BankPoint> output)
        {
            foreach (var line in lines)
            {
                var sm = line.Samples;
                if (sm == null || sm.Count < 2 || !WantsBank(line.Kind) || (line.Style & RoadMarkings.PlainBit) != 0) continue;
                byte cls = RoadGraph.ClassOf(line.Kind);
                bool main = cls <= 2 || cls == 3 && RoadConstants.IsTwoLane(line.Lanes.Half);   // streets are plowed lower
                bool open = false;
                float lastS = 0; double2 lastDir = default;
                for (int i = 0; i < sm.Count; i++)
                {
                    var a = sm[i];
                    bool inside = In(own, a.P) || (i > 0 && In(own, sm[i - 1].P)) || (i + 1 < sm.Count && In(own, sm[i + 1].P));
                    bool ok = inside && !a.Bridge && !a.Tunnel && !a.Gallery && !a.Covered && !NearNode(line, a.S, BankClear);
                    if (!ok) { open = false; continue; }
                    var dir = i + 1 < sm.Count ? Dir(a, sm[i + 1]) : Dir(sm[i - 1], a);
                    bool last = i + 1 >= sm.Count;
                    if (!last)
                    {
                        var n = sm[i + 1];
                        last = n.Bridge || n.Tunnel || n.Gallery || n.Covered || NearNode(line, n.S, BankClear)
                            || !(In(own, n.P) || In(own, a.P) || (i + 2 < sm.Count && In(own, sm[i + 2].P)));
                    }
                    if (open && !last && a.S - lastS < BankStep && math.abs(Turn(lastDir, dir)) < BankTurn) continue;
                    // A smooth lump along the bank (the plough leaves it uneven), on the way's S: the same in every tile.
                    float u = a.S / 14f; long c = (long)math.floor(u); float f = u - c; f = f * f * (3 - 2 * f);
                    float lump = 0.75f + 0.5f * math.lerp(Rand(line.Id, c, 41), Rand(line.Id, c + 1, 41), f);
                    var dl = new double2(-dir.y, dir.x);
                    output.Add(new BankPoint
                    {
                        P = (float2)(a.P - new double2(origin.E, origin.N)), Left = (float2)dl, Y = a.RoadY, Half = line.Lanes.Half, Bank = a.Bank,
                        Base = (main ? MainBank : MinorBank) * lump, Start = !open, Main = main,
                    });
                    open = !last; lastS = a.S; lastDir = dir;
                    if (last) open = false;
                }
            }
        }

        static bool In(Bounds25833 b, double2 p) => b.Contains(new Utm33(p.x, p.y));

        /// <summary>
        /// Rally/Road's winter window (global <c>_RoadWinter</c>): as <see cref="SnowCover.ShaderParams"/> but capped at the road's
        /// <see cref="WinterRoads.MaxHalfDays"/>, so <c>smoothstep01(min(x + y·max(h, 0), z))</c> is <see cref="WinterRoads.SnowCover"/> at height h;
        /// w = 1 on the oceanic coast (the road is icy there rather than packed, <see cref="WinterRoads.At"/>).
        /// </summary>
        public static float4 RoadShaderParams(DateTime date, double lat, bool coastal)
        {
            var p = SnowCover.ShaderParams(date, lat, coastal);
            int d = WinterRoads.DaysFromCentre(date);
            float e = WinterRoads.EdgeDays, k = 0.5f / e, spring = d > 0 ? WinterRoads.SpringDays(lat) : 0f;   // the road's cap melts early too
            p.z = (WinterRoads.RoadShare * WinterRoads.MaxHalfDays - spring - math.abs(d) + e) * k;
            p.w = coastal ? 1f : 0f;
            return p;
        }

        /// <summary>
        /// Thaw 0..1: snow lies beside a bare road (the melt in spring, the first snow in autumn) — wet asphalt, slushy shoulders, grey
        /// banks. From the ground's and the road's cover at the place, and more above freezing (<paramref name="tempC"/>, NaN unknown).
        /// </summary>
        public static float Thaw(float groundCover, float roadCover, float tempC)
        {
            float snowNear = math.saturate(groundCover * 4f);
            float melt = snowNear * (1f - math.saturate(roadCover));
            if (!float.IsNaN(tempC)) melt = math.max(melt * math.saturate(0.5f + tempC / 4f), snowNear * math.saturate(tempC / 3f));
            return math.saturate(melt);
        }

        /// <summary>Debug: <c>&amp;wet=0..1</c> in the link holds the road's wetness there (rain look without rain), else null.</summary>
        public static float? WetFromQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
                if (part.StartsWith("wet=", StringComparison.Ordinal)
                    && float.TryParse(part.Substring(4), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v))
                    return math.saturate(v);
            return null;
        }
    }
}
