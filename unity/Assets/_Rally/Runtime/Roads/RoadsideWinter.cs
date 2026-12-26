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
        /// <summary>The OSM way the bank runs along (its own road: not "another road" for the drivable-surface check).</summary>
        public long Way;
        /// <summary>A run's first or last station where the road just goes on as the next run (a run ends at a tile's or a way's join,
        /// a lane change): no slope down to the ground there, the next run's bank meets it at full height (2026-12-16).</summary>
        public bool Joined;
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

        /// <summary>Ground snow cover (<see cref="Rally.Core.SnowCover.Ground"/>) from which the poles show: patchy snow or more.</summary>
        public const float PoleSnow = 0.3f;

        /// <summary>
        /// Whether the poles show: October to February and snow on the ground there (<paramref name="groundSnow"/> ≥ <see cref="PoleSnow"/>).
        /// Owner 2026-12-19: "Snow plowing sticks should only show when there is snow and in October and february" (chosen: October to
        /// February, with snow; before, R610 §5.3's 15 September to 30 April, to 31 May north of 65° N or from 700 m, snow or not).
        /// </summary>
        public static bool PoleSeason(DateTime date, float groundSnow)
            => (date.Month >= 10 || date.Month <= 2) && groundSnow >= PoleSnow;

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

        /// <summary>Set by the survey (PreviewSnow): every centre-line sample left without a bank station and why (0 outside the tile, 1 a bridge,
        /// 2 a tunnel or gallery, 3 covered, 4 a mouth).</summary>
        public static List<(double2 p, int why)> SkipLog;

        /// <summary>Extra gap (m, along the road) either side of a side road's flat band at its mouth.</summary>
        public const float MouthMargin = 2f;

        /// <summary>
        /// Within a mouth at <paramref name="s"/> (2026-12-16, owner: "piles run along the roads, but not blocking exits/side roads"): a node
        /// where another drawn way joins, its flat half + <see cref="MouthMargin"/> either side (at most <see cref="BankClear"/>). A node where the way just goes on as another way (two runs, both ending there) is no mouth. The junction's
        /// drawn fillets beyond are kept clear by the layer's drivable-surface check.
        /// </summary>
        static bool NearMouth(RoadPolyline line, float s, Dictionary<long, List<(RoadPolyline line, float s)>> atNode)
        {
            if (line.Nodes == null) return false;
            foreach (var (key, ns) in line.Nodes)
            {
                float d = math.abs(ns - s);
                if (d >= BankClear) continue;
                // The other way not among the tile's runs (a path, a track or a way that is not drawn): no mouth to keep open (2026-12-16:
                // the old 9 m gap there broke the banks along the open road; a drawn surface is still kept clear by the layer's check).
                if (!atNode.TryGetValue(key, out var l) || l.Count < 2) continue;
                bool selfEnd = ns < 0.5f || ns > line.WayLength - 0.5f;
                float clear = 0; int others = 0; bool continuation = selfEnd;
                foreach (var (o, os) in l)
                {
                    if (o == line) continue;
                    others++;
                    bool otherEnd = os < 0.5f || os > o.WayLength - 0.5f;
                    if (!otherEnd || !WantsBank(o.Kind)) continuation = false;
                    clear = math.max(clear, RoadConstants.FlatHalf(o.Lanes.Half) + MouthMargin);
                }
                if (others == 1 && continuation) continue;
                if (others > 0 && d < math.min(clear, BankClear)) return true;
            }
            return false;
        }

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
            // Which runs share each node: a join where one way just continues as the next (two ways, both ending there) is no mouth.
            var atNode = new Dictionary<long, List<(RoadPolyline line, float s)>>();
            foreach (var line in lines)
                if (line.Nodes != null)
                    foreach (var (key, ns) in line.Nodes)
                    {
                        if (!atNode.TryGetValue(key, out var l)) atNode[key] = l = new List<(RoadPolyline, float)>(2);
                        l.Add((line, ns));
                    }
            // Run ends: where exactly two banked runs end at one point, the road goes on and the bank with it.
            var ends = new List<double2>();
            foreach (var line in lines)
                if (line.Samples != null && line.Samples.Count >= 2 && WantsBank(line.Kind) && (line.Style & RoadMarkings.PlainBit) == 0)
                { ends.Add(line.Samples[0].P); ends.Add(line.Samples[line.Samples.Count - 1].P); }
            bool GoesOn(double2 p) { int n = 0; foreach (var e in ends) if (math.distancesq(e, p) < 0.25) n++; return n == 2; }
            foreach (var line in lines)
            {
                var sm = line.Samples;
                if (sm == null || sm.Count < 2 || !WantsBank(line.Kind) || (line.Style & RoadMarkings.PlainBit) != 0) continue;
                byte cls = RoadGraph.ClassOf(line.Kind);
                bool main = cls <= 2 || cls == 3 && RoadConstants.IsTwoLane(line.Lanes.Half);   // streets are plowed lower
                bool open = false, edgeBefore = false;
                float lastS = 0; double2 lastDir = default;
                for (int i = 0; i < sm.Count; i++)
                {
                    var a = sm[i];
                    bool inside = In(own, a.P) || (i > 0 && In(own, sm[i - 1].P)) || (i + 1 < sm.Count && In(own, sm[i + 1].P));
                    bool ok = inside && !a.Bridge && !a.Tunnel && !a.Gallery && !a.Covered && !NearMouth(line, a.S, atNode);
                    if (!ok)
                    {
                        SkipLog?.Add((a.P, !inside ? 0 : a.Bridge ? 1 : a.Tunnel || a.Gallery ? 2 : a.Covered ? 3 : 4));
                        open = false; edgeBefore = !inside; continue;
                    }
                    var dir = i + 1 < sm.Count ? Dir(a, sm[i + 1]) : Dir(sm[i - 1], a);
                    bool last = i + 1 >= sm.Count, edgeAfter = false;
                    if (!last)
                    {
                        var n = sm[i + 1];
                        last = n.Bridge || n.Tunnel || n.Gallery || n.Covered || NearMouth(line, n.S, atNode);
                        // At the tile's edge the neighbour tile's bank goes on from here: no slope down.
                        if (!last && !(In(own, n.P) || In(own, a.P) || (i + 2 < sm.Count && In(own, sm[i + 2].P)))) last = edgeAfter = true;
                    }
                    if (open && !last && a.S - lastS < BankStep && math.abs(Turn(lastDir, dir)) < BankTurn) continue;
                    // A smooth lump along the bank (the plough leaves it uneven), on the way's S: the same in every tile.
                    float u = a.S / 14f; long c = (long)math.floor(u); float f = u - c; f = f * f * (3 - 2 * f);
                    float lump = 0.75f + 0.5f * math.lerp(Rand(line.Id, c, 41), Rand(line.Id, c + 1, 41), f);
                    var dl = new double2(-dir.y, dir.x);
                    output.Add(new BankPoint
                    {
                        P = (float2)(a.P - new double2(origin.E, origin.N)), Left = (float2)dl, Y = a.RoadY, Half = line.Lanes.Half, Bank = a.Bank,
                        Base = (main ? MainBank : MinorBank) * lump, Start = !open, Main = main, Way = line.Id,
                        Joined = (i == 0 || i == sm.Count - 1) && GoesOn(a.P) || !open && edgeBefore || last && edgeAfter,
                    });
                    open = !last; lastS = a.S; lastDir = dir; edgeBefore = false;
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

        /// <summary>Debug: <c>&amp;wet=FILM[,PUDDLES]</c> in the link, each 0..1, holds the road's wetness and its puddles there (rain look without rain; the
        /// puddles as the film when left out), else null.</summary>
        public static (float film, float puddles)? WetFromQuery(string query)
        {
            if (string.IsNullOrEmpty(query)) return null;
            foreach (var part in query.TrimStart('?').Split('&'))
            {
                if (!part.StartsWith("wet=", StringComparison.Ordinal)) continue;
                var v = part.Substring(4).Split(',');
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (!float.TryParse(v[0], System.Globalization.NumberStyles.Float, inv, out var film)) return null;
                if (v.Length < 2 || !float.TryParse(v[1], System.Globalization.NumberStyles.Float, inv, out var puddles)) puddles = film;
                return (math.saturate(film), math.saturate(puddles));
            }
            return null;
        }
    }
}
