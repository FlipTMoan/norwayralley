using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewBridges</c> (2026-12-24, tasks/plan_20261223_tourist_sites.md package 1): the large bridges whose decks are loaded round the start.
    /// Counts, all must be 0: <c>foot_on_road</c> (a pier's or tower's foot within a ground road's carriageway or shoulder), <c>foot_in_house</c>,
    /// <c>in_car_space</c> (a leg, cable or bar 0.4–4.9 m over any road, the bridge's own decks, ramps and roads under it included, within its carriageway
    /// and shoulder). Per bridge also the deck's height against the survey in the middle and at the ends, and its steepest grade. Writes DIR/bridges.txt.
    /// <c>-previewBridgeSet cables|all|NAME,NAME…</c> (_ for a space, 2026-12-25): the same for the table's cable-carried bridges, all of them or the named ones, wherever they
    /// are: their tiles' roads built from the bundle as the game does it, one bridge after another, no pictures and no houses. Writes DIR/bridgeset.txt.
    /// <c>-previewPierSet FILE</c> (2026-12-25): the ordinary bridges in FILE (a line each: way, E, N, length, longest span), their region's roads built twice, with the old rule and
    /// with the register's piers: how many have a pier inside their longest span. Writes DIR/pierset.txt.
    /// <c>-previewPower</c>: the power lines of the coarse tiles within 3 km of the start placed again: poles in the sea, a lake or a river (must be 0; and as it was
    /// before 2026-12-25), the longest span and the lowest wire over water, spans left out over bridge decks. Writes DIR/power.txt.
    /// <c>-previewLift</c>: decks lifted over dry land under them, as before 2026-12-26 (Bridges.LiftOverLand).
    /// <c>-previewBridgesOff</c>: decks graded and drawn as before (BridgeTable.On).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool bridgeSurvey, powerSurvey, deckSet; static string bridgeSet, pierSet; static IEnumerator bridgeRun;

        static void BridgeArgs(string[] args)
        {
            bridgeSurvey = Array.IndexOf(args, "-previewBridges") >= 0; powerSurvey = Array.IndexOf(args, "-previewPower") >= 0; bridgeSet = Arg(args, "-previewBridgeSet"); pierSet = Arg(args, "-previewPierSet") ?? Arg(args, "-previewDeckSet"); deckSet = Arg(args, "-previewDeckSet") != null;
            Bridges.LiftOverLand = Array.IndexOf(args, "-previewLift") >= 0;
            BridgeTable.On = BridgePiers.On = Array.IndexOf(args, "-previewBridgesOff") < 0;
        }

        static void PowerAudit()
        {
            var source = new TileSceneryWorld(world, null, null); var sb = new StringBuilder(); int all = 0, wet = 0, was = 0, left = 0, tiles = 0; float longest = 0, lowest = float.MaxValue;
            var at = FloatingOrigin.ToUtm((float3)game.MainCamera.transform.position); var c = TileKey.At(TileKind.Coarse, at); var poles = new List<PowerPole>(); var wires = new List<WireSpan>(); var roads = new List<CarveSegment>();
            for (int j = -2; j <= 2; j++)
                for (int i = -2; i <= 2; i++)
                {
                    var k = new TileKey(TileKind.Coarse, c.I + i, c.J + j); if (k.RectDistance(at) > 3000) continue;
                    var f = source.FeaturesAt(k.Origin + new double2(k.SizeM / 2, k.SizeM / 2)); if (f?.PowerLines == null || f.PowerLines.Count == 0) continue;
                    Utm33 U(float2 p) => k.Origin + new double2(p.x, p.y);
                    roads.Clear(); source.Segments(new Bounds25833(k.Origin.E - 100, k.Origin.N - 100, k.Origin.E + k.SizeM + 100, k.Origin.N + k.SizeM + 100), k.Origin, roads);
                    PowerLines.Build(f, k.Origin, k.SizeM, poles, wires, roads); foreach (var p in poles) if (source.InWater(U(p.Pos))) was++;
                    PowerLines.Build(f, k.Origin, k.SizeM, poles, wires, roads, p => source.InWater(U(p)), p => source.Ground(U(p))); tiles++; all += poles.Count; left += PowerLines.SpansOverDecks;
                    foreach (var p in poles) if (source.InWater(U(p.Pos))) { wet++; var ll = Proj.ToLatLon(U(p.Pos)); sb.AppendLine(FormattableString.Invariant($"  in water: {ll.Lat:0.00000},{ll.Lon:0.00000}")); }
                    foreach (var w in wires)
                    {
                        float span = math.distance(w.A, w.B), ga = source.Ground(U(w.RootA)), gb = source.Ground(U(w.RootB)); if (source.FeaturesAt(U(w.RootB)) == null) continue;
                        for (int q = 1; q < 40; q++) { float t = q / 40f; if (!source.InWater(U(math.lerp(w.A, w.B, t)))) continue; longest = math.max(longest, span); lowest = math.min(lowest, math.lerp(ga + w.Ha, gb + w.Hb, t) - 4 * w.Sag * t * (1 - t) - source.Ground(U(math.lerp(w.A, w.B, t)))); }
                    }
                }
            sb.Insert(0, FormattableString.Invariant($"tiles {tiles} poles {all} power_poles_in_water {wet} (before {was}); longest span over water {longest:0} m, lowest wire over it {(lowest < 1e9f ? lowest : 0):0.0} m, spans left out over decks {left}\n"));
            File.WriteAllText(Path.Combine(outDir, "power.txt"), sb.ToString()); Debug.Log("PreviewShots power: " + sb.ToString().TrimEnd());
        }

        sealed class BridgeCounts
        {
            public int Bridges, Feet, FootRoad, FootHouse, InSpace; public readonly StringBuilder Text = new StringBuilder(); public readonly List<string> Bad = new List<string>();
            public readonly List<(float grade, float over, string name)> Ends = new List<(float, float, string)>(); public readonly List<(float extra, string name, bool thin)> Steep = new List<(float, string, bool)>();
            string Sums()
            {
                Ends.Sort((x, y) => y.grade.CompareTo(x.grade)); Steep.Sort((x, y) => y.extra.CompareTo(x.extra)); var s = new StringBuilder();
                s.Append($"decks over 2 % steeper than surveyed {Steep.FindAll(x => !x.thin && x.extra > 0.02f).Count}, over 4 % {Steep.FindAll(x => !x.thin && x.extra > 0.04f).Count}; roads on over 8 % {Ends.FindAll(x => x.grade > 0.08f).Count}, over 12 % {Ends.FindAll(x => x.grade > 0.12f).Count} of {Ends.Count}\nsteepest decks:");
                foreach (var x in Steep.FindAll(x => !x.thin).GetRange(0, math.min(12, Steep.FindAll(x => !x.thin).Count))) s.Append(FormattableString.Invariant($" {x.name} +{x.extra * 100:0.0};"));
                s.Append("\nsteepest roads on:"); foreach (var x in Ends.GetRange(0, math.min(16, Ends.Count))) s.Append(FormattableString.Invariant($" {x.name} {x.grade * 100:0.0};"));
                return s.Append('\n').ToString();
            }
            public override string ToString() => $"bridges {Bridges} feet {Feet} foot_on_road {FootRoad} foot_in_house {FootHouse} in_car_space {InSpace}\n{(Bad.Count > 0 ? "with a count: " + string.Join(", ", Bad) + "\n" : "")}{(Ends.Count > 0 ? Sums() : "")}{Text}";
        }

        static void BridgeAudit()
        {
            var n = new BridgeCounts();
            if (game.BridgeLayer != null) foreach (var (b, parts, deck, tiles) in game.BridgeLayer.WithDecks()) AuditBridge(n, b, parts, deck, tiles, world.Roads, p => world.BaseHeightAt(p), world);
            File.WriteAllText(Path.Combine(outDir, "bridges.txt"), n.ToString());
            Debug.Log("PreviewShots bridges: " + n.ToString().TrimEnd());
        }

        static void AuditBridge(BridgeCounts n, BridgeSpec b, BridgeParts parts, DeckAt deck, int tiles, IRoadQuery roads, Func<Utm33, float> ground, TileWorld houses, List<RoadPolyline> lines = null)
        {
            n.Bridges++; int before = n.FootRoad + n.FootHouse + n.InSpace; var sb = n.Text;
            Utm33 U(float2 p) => new Utm33(b.Origin.x + p.x, b.Origin.y + p.y);
            string At(float2 p) { var ll = Proj.ToLatLon(U(p)); return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}"); }
            void Space(float3 p, string what, ref bool hit)
            {
                if (hit) return;
                foreach (var lay in new[] { RoadLayer.Ground, RoadLayer.Deck })
                    if (roads.Nearest(U(p.xz), 12, lay, out var h) && !h.Tunnel && h.Distance < h.Flat - 0.05 && p.y > h.RoadY + 0.4f && p.y < h.RoadY + 4.9f)
                    { hit = true; n.InSpace++; sb.AppendLine(FormattableString.Invariant($"  in_car_space {b.Name}: {what} at {At(p.xz)}, {p.y - h.RoadY:0.0} m over way {h.Id}, {h.Distance:0.0} of {h.Flat:0.0} m from its middle")); return; }
            }
            foreach (var (c, h, dir) in parts.Feet)
            {
                n.Feet++; var across = new float2(-dir.y, dir.x); float g = ground(U(c.xz)); bool hit = false, road = false, house = false;
                for (int i = -1; i <= 1; i++)
                    for (int j = -2; j <= 2; j++)
                    {
                        var p = c.xz + dir * (h.x * i) + across * (h.z * j / 2);
                        for (float y = c.y - h.y; y <= c.y + h.y; y += 1f) Space(new float3(p.x, y, p.y), "a leg", ref hit);
                        if (c.y - h.y > g + 1) continue;   // not at the ground
                        if (!road && roads.Nearest(U(p), 12, RoadLayer.Ground, out var r) && !r.Bridge && !r.Tunnel && r.Distance < r.Flat && c.y + h.y > r.RoadY + 0.3f)
                        { road = true; n.FootRoad++; sb.AppendLine(FormattableString.Invariant($"  foot_on_road {b.Name}: {At(p)} way {r.Id}, {r.Distance:0.0} m from its middle")); }
                        if (house || houses == null) continue;
                        var set = houses.BuildingsAt(U(p));
                        if (set != null) foreach (var x in set.Boxes)
                        {
                            var d = (float2)(new double2(U(p).E, U(p).N) - x.Centre); float cs = math.sin(x.Yaw), sn = math.cos(x.Yaw);   // the long axis, yaw from north
                            if (math.abs(d.x * cs + d.y * sn) < x.HalfLength && math.abs(-d.x * sn + d.y * cs) < x.HalfWidth) { house = true; n.FootHouse++; sb.AppendLine($"  foot_in_house {b.Name}: {At(p)}"); break; }
                        }
                    }
            }
            foreach (var list in new[] { parts.Main, parts.Web })
                foreach (var r in list) { bool hit = false; int m = (int)math.ceil(math.distance(r.A, r.B)); for (int i = 0; i <= m; i++) { var q = math.lerp(r.A, r.B, (float)i / math.max(1, m)); float at = b.Station(b.Origin + new double2(q.x, q.z), out _); deck(at, out _, out _, out float t, out _); if (q.y < t - 1.2f || q.y > t + 0.3f || at <= 0 || at >= b.Length) Space(q, "a cable or bar", ref hit); } }   // a truss's lower chord lies level with the slab
            var tri = new float3[3]; int at3 = 0;
            foreach (var c in parts.Solid.Corners())
            {
                tri[at3++] = c; if (at3 < 3) continue; at3 = 0; bool hit = false;
                int m = math.clamp((int)math.ceil(math.max(math.distance(tri[0], tri[1]), math.max(math.distance(tri[1], tri[2]), math.distance(tri[2], tri[0]))) / 1.5f), 1, 24);
                for (int i = 0; i <= m && !hit; i++) for (int j = 0; i + j <= m && !hit; j++) { var q = tri[0] + (tri[1] - tri[0]) * ((float)i / m) + (tri[2] - tri[0]) * ((float)j / m); float at = b.Station(b.Origin + new double2(q.x, q.z), out float off); deck(at, out _, out _, out float t, out _); if (q.y < t - 1.2f || q.y > t + 0.3f) Space(q, "a face", ref hit); }   // within the slab's own depth: the deck's business, not the structure's
            }
            float D(float s) { deck(s, out _, out _, out float t, out _); return t - RoadConstants.DeckTop(b.RoadY(s)); }
            float steep = 0, real = 0;
            for (float s = 0; s + 5 <= b.Length; s += 5) { deck(s, out _, out _, out float t0, out _); deck(s + 5, out _, out _, out float t1, out _); steep = math.max(steep, math.abs(t1 - t0) / 5); real = math.max(real, math.abs(b.RoadY(s + 5) - b.RoadY(s)) / 5); }
            if (steep > 0.1f || steep > real + 0.03f)   // where: the deck every 5 m round its steepest place
                for (float s = 0; s + 5 <= b.Length; s += 5)
                {
                    deck(s, out _, out _, out float ta, out _); deck(s + 5, out _, out _, out float tb, out _); if (math.abs(tb - ta) / 5 < steep - 1e-4f) continue;
                    sb.Append(FormattableString.Invariant($"  steepest {b.Name} at {s:0} m:")); for (float q = math.max(0, s - 40); q <= math.min(b.Length, s + 45); q += 5) { deck(q, out _, out _, out float t, out _); sb.Append(FormattableString.Invariant($" {q:0}:{t - 0.2f:0.0}/{b.RoadY(q):0.0}")); }
                    sb.AppendLine(); break;
                }
            string ends = lines == null ? "not asked" : $"{Beyond(n, b, lines, false)} west, {Beyond(n, b, lines, true)} east"; n.Steep.Add((steep - real, b.Name, (b.Form & 256) != 0));
            if ((b.Form & 256) == 0 && (math.abs(D(b.Length / 2)) > 0.5f || steep - real > 0.06f))   // not on the survey: the deck every 20th, against it
            { sb.Append("  profile (deck/survey):"); for (int i = 0; i <= 20; i++) { float s = b.Length * i / 20; deck(s, out _, out _, out float t, out _); sb.Append(FormattableString.Invariant($" {t - 0.2f:0.0}/{b.RoadY(s):0.0}")); } sb.AppendLine(); }
            if (n.FootRoad + n.FootHouse + n.InSpace > before) n.Bad.Add($"{b.Name} {n.FootRoad + n.FootHouse + n.InSpace - before}");
            sb.AppendLine(FormattableString.Invariant($"{b.Name}: {b.Kind}, {b.Length:0} m, {tiles} tiles, deck over the survey: {D(0):0.0} at the west end, {D(b.Length / 2):0.00} in the middle, {D(b.Length):0.0} at the east end; steepest {steep * 100:0.0} %, surveyed {((b.Form & 256) != 0 ? "too thinly" : FormattableString.Invariant($"{real * 100:0.0} %"))}; the road on: {ends}"));
        }

        /// <summary>The roads that run on past an end of the bridge: the steepest 10 m along any of them within 100 m of it.</summary>
        static string Beyond(BridgeCounts n, BridgeSpec b, List<RoadPolyline> lines, bool east)
        {
            var end = b.Origin + (double2)b.At(east ? b.Length : 0, out var dir); if (!east) dir = -dir; float worst = 0; long way = 0;
            foreach (var l in lines)
            {
                var ss = l.Samples; if (ss == null || l.Kind == "service" || l.Kind == "track") continue;
                for (int i = 0; i + 2 < ss.Count; i++)
                {
                    if (ss[i].Tunnel || ss[i + 2].Tunnel) continue;   // (decks that go on count too: a causeway in the sea is spanned like one)
                    var d = (float2)(ss[i + 1].P - end); if (math.length(d) > 100 || math.abs(d.x * dir.y - d.y * dir.x) > 12 || math.dot(d, dir) < -3) continue;
                    float g = math.abs(ss[i + 2].RoadY - ss[i].RoadY) / math.max(1, ss[i + 2].S - ss[i].S); if (g > worst) { worst = g; way = l.Id; }
                }
            }
            string near = "";
            if (way == 0 || worst > 0.12f)   // none measured, or steep: what is drawn there, its height over the survey's end
                foreach (var l in lines)
                    if (l.Samples != null) foreach (var x in l.Samples)
                    {
                        var d = (float2)(x.P - end); float along = math.dot(d, dir); if (math.length(d) > 110 || along < -12 || math.abs(d.x * dir.y - d.y * dir.x) > 12) continue;
                        near += FormattableString.Invariant($" [{l.Id} {l.Kind}{(x.Bridge ? " bridge" : x.Tunnel ? " tunnel" : "")} {along:0}: {x.RoadY - b.RoadY(east ? b.Length : 0):0.0}]"); if (near.Length > 5000) break;
                    }
            if (near != "") n.Text.AppendLine($"  drawn beyond, {b.Name} {(east ? "east" : "west")}:{near}");
            n.Ends.Add((worst, 0, b.Name + (east ? " east" : " west"))); return FormattableString.Invariant($"{worst * 100:0.0} % (way {way})");
        }

        sealed class NoTerrain : IDemSource { public Task<HeightGrid> Fetch(Bounds25833 b, float cell, CancellationToken ct, ProgressCallback progress = null) => Task.FromResult<HeightGrid>(null); }

        /// <summary>One tick of -previewBridgeSet; true when it is done.</summary>
        static bool BridgeSetTick()
        {
            bridgeRun ??= pierSet != null ? PierSet() : BridgeSet();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < 200) { WorkBudget.Reset(); if (!bridgeRun.MoveNext()) return true; if (bridgeRun.Current != null) return false; }   // something to wait for
            return false;
        }

        static IEnumerator PierSet()
        {
            T Of<T>(string field) => (T)typeof(GameController).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var regions = Of<RoadRegions>("roadRegions"); var dem = new BundleDem(Of<BundleSource>("bundle"), new NoTerrain()); var ct = CancellationToken.None; var wait = new object(); var iv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new StringBuilder(); int n = 0, left = 0; var bad = new int[2]; var count = new int[2];
            foreach (var line in File.ReadAllLines(pierSet))
            {
                var v = line.Split(' '); long way = long.Parse(v[0]); var p = new double2(double.Parse(v[1], iv), double.Parse(v[2], iv)); float length = float.Parse(v[3], iv), span = float.Parse(v[4], iv);
                var r = RegionKey.Of(p); using var ground = new RoadGround((x, cell, c) => dem.Fetch(x, cell, c));
                var region = regions.Region(new RoadRegions.Key(r.I, r.J), ct); while (!region.IsCompleted) yield return wait;
                var data = region.Status == TaskStatus.RanToCompletion ? region.Result : null; if (data == null) { left++; continue; }
                var under = RoadGraph.GroundTilesFor(r, data, null); var sw = System.Diagnostics.Stopwatch.StartNew(); bool ok = true;
                while (!ground.Ready(under, ct)) { if (sw.ElapsedMilliseconds > 20000) { ok = false; break; } yield return wait; }
                if (!ok) { left++; continue; }
                ground.Hold(under); var said = new string[2]; bool whole = true; var gaps = new float[2]; var some = new int[2];
                for (int pass = 0; pass < 2 && whole; pass++)
                {
                    if (deckSet) Bridges.LiftOverLand = Bridges.LevelToTheEnd = pass == 0; else BridgePiers.On = pass == 1;
                    RoadNetwork net = null;
                    for (var build = RoadNetwork.BuildSteps(r, data, ground.HeightAt, new WaterProbe(null, ground.HeightAt).Wet, x => net = x, 50); build.MoveNext();) yield return null;
                    var at = new List<float> { 0 }; float seen = 0;
                    if (net != null) foreach (var pc in net.Pieces) if (pc.Way == way) { seen += pc.S[pc.S.Length - 1] - pc.S[0]; for (int i = 0; i < pc.S.Length; i++) if (pc.Pier[i]) at.Add(pc.S[i]); }
                    if (deckSet && net != null)   // the deck's steepest 5 m, its ends and middle, the steepest of the roads that share its end nodes within 40 m
                    {
                        double steep = 0, mid = 0, beyond = 0; string where = ""; bool deckProfile = Array.IndexOf(Environment.GetCommandLineArgs(), "-previewDeckProfile") >= 0; var hs = new List<(float s, double h)>(); var nodes = new HashSet<long>();
                        foreach (var pc in net.Pieces) if (pc.Way == way) { nodes.Add(RoadGraph.NodeKey(pc.Raw.Nodes[0])); nodes.Add(RoadGraph.NodeKey(pc.Raw.Nodes[pc.Raw.Nodes.Count - 1])); for (int i = 0; i < pc.S.Length; i++) hs.Add((pc.S[i], pc.Heights[i])); }
                        hs.Sort((x, y) => x.s.CompareTo(y.s)); for (int i = 1; i < hs.Count; i++) if (hs[i].s - hs[i - 1].s > 0.5f) steep = math.max(steep, math.abs(hs[i].h - hs[i - 1].h) / (hs[i].s - hs[i - 1].s));
                        if (hs.Count > 0) mid = hs[hs.Count / 2].h;
                        foreach (var pc in net.Pieces)
                            if (pc.Way != way && pc.Raw.Nodes.Count > 1)
                                for (int e = 0; e < 2; e++)
                                    if (nodes.Contains(RoadGraph.NodeKey(pc.Raw.Nodes[e == 0 ? 0 : pc.Raw.Nodes.Count - 1])))
                                        for (int i = 1; i < pc.S.Length; i++) { double d = e == 0 ? pc.S[i] : pc.RawLength - pc.S[i - 1]; if (d < 40 && pc.S[i] - pc.S[i - 1] > 0.5f) { double q = math.abs(pc.Heights[i] - pc.Heights[i - 1]) / (pc.S[i] - pc.S[i - 1]); if (q > beyond) { beyond = q; where = FormattableString.Invariant($"{pc.Way}{(pc.Bridge[i] ? " bridge" : "")} at {d:0}: {pc.Heights[i - 1]:0.0} {pc.Heights[i]:0.0}"); } } }
                        said[pass] = hs.Count == 0 ? "" : FormattableString.Invariant($"steepest {steep * 100:0} % ends {hs[0].h:0.0} {hs[hs.Count - 1].h:0.0} middle {mid:0.0} road on {beyond * 100:0} %") + (beyond > 0.08 ? $" ({where})" : "") + (deckProfile ? " profile" + string.Concat(hs.ConvertAll(x => FormattableString.Invariant($" {x.s:0}:{x.h:0.0}"))) : "");
                    }
                    if (seen < length - 3) { whole = false; break; }   // not all of it in this region
                    at.Sort(); at.Add(length); some[pass] = at.Count - 2; for (int i = 1; i < at.Count; i++) gaps[pass] = math.max(gaps[pass], at[i] - at[i - 1]); said[pass] = deckSet ? said[pass] : string.Join(",", at.GetRange(1, at.Count - 2).ConvertAll(x => x.ToString("0", iv)));
                }
                BridgePiers.On = true; if (deckSet) Bridges.LiftOverLand = Bridges.LevelToTheEnd = false; if (!whole) { left++; continue; }
                n++; for (int pass = 0; pass < 2; pass++) { count[pass] += some[pass]; if (gaps[pass] < 0.9f * span - 2.5f) bad[pass]++; }   // (piers stand on samples 5 m apart)
                sb.AppendLine(FormattableString.Invariant($"{way} {length:0} m, longest span {span:0} m: before [{said[0]}], now [{said[1]}]{(gaps[1] < 0.9f * span - 2.5f ? "  PIER IN THE LONGEST SPAN" : "")}"));
                if (n % 20 == 0) Debug.Log($"PreviewShots pierset: {n} done, {bad[0]} before, {bad[1]} now");
            }
            File.WriteAllText(Path.Combine(outDir, "pierset.txt"), $"bridges {n} (left out {left}) with a pier in the longest span before {bad[0]} now {bad[1]}; piers before {count[0]} now {count[1]}\n{sb}");
        }

        static IEnumerator BridgeSet()
        {
            T Of<T>(string field) => (T)typeof(GameController).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var regions = Of<RoadRegions>("roadRegions"); var surfaces = Of<NvdbSource>("surfaceSource"); var dem = new BundleDem(Of<BundleSource>("bundle"), new NoTerrain());
            var ct = CancellationToken.None; var wait = new object(); var n = new BridgeCounts(); var names = new HashSet<string>(bridgeSet.Replace('_', ' ').Split(',')); int left = 0;
            foreach (var b in BridgeTable.All)
            {
                if (!(bridgeSet == "all" || names.Contains("cables") && b.Kind <= BridgeKind.CableStayed || names.Contains(b.Name))) continue;
                using var ground = new RoadGround((x, cell, c) => dem.Fetch(x, cell, c)); var roads = new RoadGraph(); var tubes = new NeighbourTubes(); var layer = new BridgeShapeLayer(null, ground.HeightAt, () => roads);
                var tiles = new List<TileKey>(); var drawn = new List<RoadPolyline>();
                for (float s = -100; s <= b.Length + 100; s += 50) { var p = b.Origin + (double2)b.At(s, out _); var k = TileKey.At(TileKind.Coarse, new Utm33(p.x, p.y)); if (!tiles.Contains(k)) tiles.Add(k); }
                var sw = System.Diagnostics.Stopwatch.StartNew(); bool ok = true;
                foreach (var key in tiles)
                {
                    foreach (var r in RoadGraph.RegionsFor(key))
                    {
                        if (roads.HasNetwork(r)) continue;
                        var region = regions.Region(new RoadRegions.Key(r.I, r.J), ct); while (!region.IsCompleted) yield return wait;
                        var data = region.Status == TaskStatus.RanToCompletion ? region.Result : null; if (data == null) { ok = false; break; }
                        List<RoadWay> context = null; SharedTubes shared = null; sw.Restart();
                        for (var around = tubes.Steps(r, data, regions, ground, wait, (c, x) => { context = c; shared = x; }); around.MoveNext();) { if (sw.ElapsedMilliseconds > 20000) { ok = false; break; } yield return around.Current; }
                        if (!ok) break;
                        var under = RoadGraph.GroundTilesFor(r, data, context); sw.Restart();
                        while (!ground.Ready(under, ct)) { if (sw.ElapsedMilliseconds > 20000) { ok = false; break; } yield return wait; }
                        if (!ok) break;
                        ground.Hold(under);
                        for (var build = roads.EnsureNetworkSteps(r, () => data, ground.HeightAt, new WaterProbe(null, ground.HeightAt).Wet, context, shared); build.MoveNext();) yield return null;
                    }
                    if (!ok) break;
                    var own = regions.ForTile(key, ct); while (!own.IsCompleted) yield return wait;
                    var widths = surfaces.FetchSurfaces(RoadGraph.SurfaceQueryBounds(key), ct); while (!widths.IsCompleted) yield return wait;
                    var mine = RoadGround.TilesFor(key, own.Result); sw.Restart();
                    while (!ground.Ready(mine, ct)) { if (sw.ElapsedMilliseconds > 20000) { ok = false; break; } yield return wait; }
                    if (!ok) break;
                    ground.Hold(mine); var lines = new List<RoadPolyline>();
                    for (var grade = roads.SetTileSteps(lines, key, own.Result, ground.HeightAt, widths.Status == TaskStatus.RanToCompletion ? widths.Result : null); grade.MoveNext();) yield return null;
                    layer.SetDeck(key, lines); drawn.AddRange(lines);
                }
                bool found = false;
                if (ok) foreach (var (spec, parts, deck, count) in layer.WithDecks()) if (spec == b) { found = true; AuditBridge(n, b, parts, deck, count, roads, ground.HeightAt, null, drawn); }
                if (ok && !BridgeTable.On) { found = true; n.Bridges++; n.Text.AppendLine($"{b.Name}: as before; the road on: {Beyond(n, b, drawn, false)} west, {Beyond(n, b, drawn, true)} east"); }
                if (!found) { left++; n.Text.AppendLine($"{b.Name}: {(ok ? "no deck of the map on it" : "roads or ground not on this machine")}"); }
                layer.Dispose();
                Debug.Log($"PreviewShots bridgeset: {b.Name} done, {n.Bridges} checked, {left} without a deck, in_car_space {n.InSpace}, foot_on_road {n.FootRoad}");
                yield return null;
            }
            File.WriteAllText(Path.Combine(outDir, "bridgeset.txt"), $"without a deck {left}\n{n}");
        }
    }
}
