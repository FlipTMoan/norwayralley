using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Roads;
using Rally.World;
using Rally.Gameplay;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// Near-duplicate survey (audit 2026-12-14, editor only, <c>-previewDupes [R]</c>, default 1500 m, or with <c>-previewTunnels</c> / <c>-previewAll</c>): per kind, pairs of placed objects closer
    /// than a kind radius within R m of the car — street-light masts (&lt; 3 m), sign posts (&lt; 1 m) and plates with the same code
    /// (&lt; 2 m), signal poles (&lt; 1.5 m), speed cameras (&lt; 10 m), the same tile drawn by two GameObjects (a placer run twice), and
    /// road pieces of different ways lying on each other (parallel, centre lines closer than a quarter of the sum of their widths over
    /// &gt; 10 m, no shared node there). Placed objects read from the layers by reflection (no runtime change). Writes DIR/dupes.txt.
    /// </summary>
    public static partial class PreviewShots
    {
        static object FieldOfType(object o, Type t)
        {
            if (o == null) return null;
            foreach (var f in o.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                if (t.IsAssignableFrom(f.FieldType)) return f.GetValue(o);
            return null;
        }
        static object DField(object o, string name) => o?.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(o);

        static List<(double score, string spec)> DupeAudit(double R)
        {
            var poses = new List<(double, string)>();
            var car = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position).xz);
            var c2 = new double2(car.E, car.N);
            var sb = new StringBuilder($"# near-duplicates within {R:0} m of {LL(c2)}\n");
            var rows = new List<string>();
            void Pairs(string kind, List<(double2 p, string key, string info)> items, double radius, bool sameKey)
            {
                items.RemoveAll(x => math.distance(x.p, c2) > R);
                var grid = new Dictionary<(long, long), List<int>>();
                for (int i = 0; i < items.Count; i++)
                {
                    var k = ((long)math.floor(items[i].p.x / radius), (long)math.floor(items[i].p.y / radius));
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>();
                    l.Add(i);
                }
                int n = 0, exact = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    long gx = (long)math.floor(items[i].p.x / radius), gy = (long)math.floor(items[i].p.y / radius);
                    for (long dx = -1; dx <= 1; dx++) for (long dy = -1; dy <= 1; dy++)
                    {
                        if (!grid.TryGetValue((gx + dx, gy + dy), out var l)) continue;
                        foreach (int j in l)
                        {
                            if (j <= i) continue;
                            if (sameKey && items[i].key != items[j].key) continue;
                            double d = math.distance(items[i].p, items[j].p);
                            if (d >= radius) continue;
                            n++; if (d < 0.05) exact++;
                            if (rows.Count < 4000) rows.Add(FormattableString.Invariant($"{kind,-22} {LL(items[i].p)} d {d:0.00} a [{items[i].info}] b [{items[j].info}]"));
                            if (poses.Count < 4 && math.distance(items[i].p, c2) < 900) poses.Add((120 - poses.Count, $"dupe_{kind.Replace(' ', '_')}_{poses.Count}|{LL(items[i].p + new double2(10, 6))},3|{LL(items[i].p)},2"));
                        }
                    }
                }
                sb.Append(FormattableString.Invariant($"# count {kind}: {items.Count} placed, {n} pairs closer than {radius:0.#} m ({exact} at the same spot)\n"));
            }
            // Street lights
            var lights = new List<(double2, string, string)>();
            var lightLayer = FieldOfType(game, typeof(Rally.World.LightLayer));
            if (DField(lightLayer, "tiles") is IDictionary lt)
                foreach (var tl in lt.Values)
                    if (DField(tl, "Posts") is List<LightPost> posts)
                        foreach (var p in posts) lights.Add((new double2(p.Position.E, p.Position.N), "", $"id {p.Id} {(p.Filled ? "filled" : "nvdb")}"));
            Pairs("street light", lights, 3, false);
            // Signs: posts < 1 m; plates with the same code < 2 m
            var signPosts = new List<(double2, string, string)>(); var plates = new List<(double2, string, string)>();
            var signLayer = FieldOfType(game, typeof(Rally.World.SignLayer));
            if (DField(signLayer, "tiles") is IDictionary st)
                foreach (var ts in st.Values)
                    if (DField(ts, "Posts") is List<SignPost> posts)
                        foreach (var p in posts)
                        {
                            var q = new double2(p.Position.E, p.Position.N);
                            signPosts.Add((q, "", $"post {p.Id} plates {p.Plates.Count}"));
                            foreach (var pl in p.Plates) plates.Add((q, pl.Plate?.Code ?? pl.Plate?.Number ?? "?", $"post {p.Id} plate {pl.Plate?.Id} {pl.Plate?.Number}"));
                        }
            Pairs("sign post", signPosts, 1, false);
            Pairs("sign plate same code", plates, 2, true);
            // Sight signs (World/Sights, 2026-12-18): one bus-stop sign a stop side — no two within StopMergeM on one side of the road, none
            // within NvdbStopSignM of an NVDB 512 post on its side (that post is the stop's sign); brown sight signs < 1 m.
            var nvdb512 = new List<double2>();
            if (DField(signLayer, "tiles") is IDictionary st512)
                foreach (var ts in st512.Values)
                    if (DField(ts, "Posts") is List<SignPost> posts)
                        foreach (var p in posts)
                            foreach (var pl in p.Plates)
                                if (pl.Plate?.Number == "512") { nvdb512.Add(new double2(p.Position.E, p.Position.N)); break; }
            var sightSpots = new List<(Utm33 p, bool bus)>();
            var sightLayer = FieldOfType(game, typeof(Rally.World.SightLayer)) as Rally.World.SightLayer;
            if (sightLayer != null)
            {
                // The layer builds a tile a frame, so at survey time some near tiles may still wait: build every near tile's sights here as
                // the game would, on the same world (roads, houses, the placed NVDB signs), for the counts only.
                var sw = new Rally.World.TileSightWorld(world, signLayer as Rally.World.SignLayer, lightLayer as Rally.World.LightLayer);
                var ck = TileKey.At(TileKind.Coarse, car);
                int rr = (int)math.ceil(R / TileScheduler.CoarseSize);
                var houseBoxes = new List<FootprintBox>();
                int tilesBuilt = 0, merged = 0, byNvdb = 0;
                for (int dj = -rr; dj <= rr; dj++)
                    for (int di = -rr; di <= rr; di++)
                    {
                        var k = new TileKey(TileKind.Coarse, ck.I + di, ck.J + dj);
                        if (k.RectDistance(car) > Rally.World.SightLayer.NearRadius) continue;
                        var f = world.FeaturesAt(k.Origin + new double2(k.SizeM / 2, k.SizeM / 2));
                        if (f?.Sights == null) continue;
                        houseBoxes.Clear(); sw.Houses(k.Bounds, houseBoxes);
                        var sst = new Rally.World.SightStats();
                        Rally.World.SightLayer.Build(k, f.Sights, sw, true, houseBoxes, new Rally.World.SightMesh(), new Rally.World.WaterfallMesh(), sst);
                        sightSpots.AddRange(sst.SignSpots); merged += sst.StopsMerged; byNvdb += sst.ByNvdbSign; tilesBuilt++;
                        Debug.Log($"PreviewShots dupes: sights {k} built for the survey: {sst}");
                    }
                sw.Dispose();
                sb.Append(FormattableString.Invariant($"# sights built for the survey: {tilesBuilt} near tiles, bus stops merged {merged}, left to NVDB 512 {byNvdb}\n"));
            }
            var brown = new List<(double2, string, string)>();
            var bus = new List<double2>();
            foreach (var (p, isBus) in sightSpots)
            {
                var q = new double2(p.E, p.N);
                if (math.distance(q, c2) > R) continue;
                if (isBus) bus.Add(q); else brown.Add((q, "", "sight sign"));
            }
            Pairs("sight sign post", brown, 1, false);
            int busPairs = 0, busByNvdb = 0;
            for (int i = 0; i < bus.Count; i++)
            {
                if (world.Roads == null || !world.Roads.Nearest(new Utm33(bus[i].x, bus[i].y), 40, out var hit)) continue;
                double side = Rally.World.SightRules.Lateral(bus[i], hit);
                for (int j = i + 1; j < bus.Count; j++)
                {
                    double d = math.distance(bus[i], bus[j]);
                    if (d >= Rally.World.SightRules.StopMergeM || Rally.World.SightRules.Lateral(bus[j], hit) * side <= 0) continue;
                    busPairs++;
                    if (rows.Count < 4000) rows.Add(FormattableString.Invariant($"{"bus-stop sign pair",-22} {LL(bus[i])} d {d:0.00} (sights, same side)"));
                }
                foreach (var q in nvdb512)
                {
                    double d = math.distance(bus[i], q);
                    if (d >= Rally.World.SightRules.NvdbStopSignM || Rally.World.SightRules.Lateral(q, hit) * side <= 0) continue;
                    busByNvdb++;
                    if (rows.Count < 4000) rows.Add(FormattableString.Invariant($"{"bus-stop sign by 512",-22} {LL(bus[i])} d {d:0.00} (sights sign, NVDB 512 post {LL(q)})"));
                    break;
                }
            }
            sb.Append(FormattableString.Invariant($"# count bus-stop sign pairs on one side (sights, < {Rally.World.SightRules.StopMergeM:0} m): {busPairs} of {bus.Count} signs\n"));
            sb.Append(FormattableString.Invariant($"# count bus-stop signs beside an NVDB 512 on their side (sights, < {Rally.World.SightRules.NvdbStopSignM:0} m): {busByNvdb} of {bus.Count} signs ({nvdb512.Count} NVDB 512 posts)\n"));
            // Signal poles
            var sig = new List<(double2, string, string)>();
            var sigLayer = FieldOfType(game, typeof(Rally.World.SignalLayer));
            if (DField(sigLayer, "tiles") is IDictionary gt)
                foreach (var tg in gt.Values)
                    if (DField(tg, "Plants") is List<TrafficPlant> plants)
                        foreach (var pl in plants) foreach (var po in pl.Poles) sig.Add((new double2(po.Position.E, po.Position.N), "", $"plant {pl.Id} pole {po.Id}"));
            Pairs("signal pole", sig, 1.5, false);
            // Speed cameras
            var cams = new List<(double2, string, string)>();
            var camSys = FieldOfType(game, typeof(Rally.Gameplay.SpeedCameraSystem));
            var camLayer = FieldOfType(camSys, typeof(Rally.World.SpeedCameraLayer));
            if (DField(camLayer, "sites") is IDictionary cs)
                foreach (var d in cs.Values) if (DField(d, "Site") is CameraSite s) cams.Add((new double2(s.Gate.E, s.Gate.N), "", $"site {s.Id} {s.Name}"));
            Pairs("speed camera", cams, 10, false);
            // A tile drawn twice: two active GameObjects with the same name.
            var names = new Dictionary<string, int>();
            foreach (var go in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
            {
                if (!go.gameObject.activeInHierarchy || go.parent == null || go.parent.name != "World") continue;
                names[go.name] = names.TryGetValue(go.name, out var k) ? k + 1 : 1;
            }
            int twice = 0;
            foreach (var kv in names) if (kv.Value > 1 && kv.Key.Contains("(")) { twice++; rows.Add($"same name twice       {kv.Key} x{kv.Value}"); }
            sb.Append($"# count tile objects drawn twice (same name under World): {twice}\n");
            // Roads on roads: pieces of different ways, parallel, centre lines close, no shared node, over > 10 m.
            var pieces = new List<NetPiece>();
            foreach (var rk in RegionKey.Touching(car.E - R, car.N - R, car.E + R, car.N + R))
            {
                var net = ((RoadGraph)world.Roads).NetworkOf(rk);
                if (net == null) continue;
                foreach (var pc in net.Pieces) if (pc.Heights != null && pc.Max.x >= car.E - R && pc.Min.x <= car.E + R && pc.Max.y >= car.N - R && pc.Min.y <= car.N + R) pieces.Add(pc);
            }
            var segGrid = new Dictionary<(int, int), List<(int p, int i)>>();
            for (int p = 0; p < pieces.Count; p++)
                for (int i = 0; i + 1 < pieces[p].Points.Count; i++)
                {
                    var m = (pieces[p].Points[i] + pieces[p].Points[i + 1]) * 0.5;
                    var k = ((int)math.floor(m.x / 20), (int)math.floor(m.y / 20));
                    if (!segGrid.TryGetValue(k, out var l)) segGrid[k] = l = new List<(int, int)>();
                    l.Add((p, i));
                }
            var overlap = new Dictionary<(long, long), double>();
            var where = new Dictionary<(long, long), double2>();
            foreach (var kv in segGrid)
                foreach (var (pa, ia) in kv.Value)
                {
                    var A = pieces[pa]; double2 a0 = A.Points[ia], a1 = A.Points[ia + 1], am = (a0 + a1) * 0.5; double la = math.distance(a0, a1);
                    if (la < 1e-3 || math.distance(am, c2) > R) continue;
                    double2 ta = (a1 - a0) / la;
                    double bestOv = 0; long bestWay = 0;
                    for (int dx = -1; dx <= 1; dx++) for (int dy = -1; dy <= 1; dy++)
                    {
                        if (!segGrid.TryGetValue((kv.Key.Item1 + dx, kv.Key.Item2 + dy), out var l)) continue;
                        foreach (var (pb, ib) in l)
                        {
                            var B = pieces[pb];
                            if (B.Way == A.Way || math.abs(B.Heights[ib] - A.Heights[ia]) > 2.5) continue;
                            double2 b0 = B.Points[ib], b1 = B.Points[ib + 1]; double lb = math.distance(b0, b1); if (lb < 1e-3) continue;
                            double2 tb = (b1 - b0) / lb;
                            if (math.abs(math.dot(ta, tb)) < 0.985) continue;   // within 10°
                            double t = math.clamp(math.dot(am - b0, tb), 0, lb); double d = math.distance(am, b0 + tb * t);
                            double lim = 0.5 * (A.Spec.Half + B.Spec.Half);   // centre lines closer than half the mean width: > 50 % overlap
                            if (d < lim && bestWay == 0) { bestWay = B.Way; bestOv = la; }
                        }
                    }
                    if (bestWay == 0) continue;
                    var key = (math.min(A.Way, bestWay), math.max(A.Way, bestWay));
                    overlap[key] = (overlap.TryGetValue(key, out var o) ? o : 0) + bestOv * 0.5;   // both pieces count it
                    where[key] = am;
                }
            int roadPairs = 0;
            var tagOf = new Dictionary<long, NetPiece>(); foreach (var pc in pieces) tagOf[pc.Way] = pc;
            string Hw(long w) => tagOf.TryGetValue(w, out var pc) && pc.Raw?.Tags != null && pc.Raw.Tags.TryGetValue("highway", out var h) ? h : "-";
            foreach (var kv in overlap)
            {
                if (kv.Value < 10) continue;
                roadPairs++;
                rows.Add(FormattableString.Invariant($"road on road          {LL(where[kv.Key])} over {kv.Value:0} m ways {kv.Key.Item1} {Hw(kv.Key.Item1)} / {kv.Key.Item2} {Hw(kv.Key.Item2)}"));
                if (poses.Count < 7 && math.distance(where[kv.Key], c2) < 900) poses.Add((110 - poses.Count, $"dupe_road_{roadPairs}|{LL(where[kv.Key] + new double2(15, 10))},8|{LL(where[kv.Key])},0"));
            }
            sb.Append($"# count road on road (different ways, > 50 % of the width, > 10 m): {roadPairs}\n");
            foreach (var r in rows) sb.Append(r).Append('\n');
            File.WriteAllText(Path.Combine(outDir, "dupes.txt"), sb.ToString());
            Debug.Log($"PreviewShots dupes: lights {lights.Count}, sign posts {signPosts.Count}, signal poles {sig.Count}, cameras {cams.Count}, road pairs {roadPairs}, twice {twice}");
            return poses;
        }
    }
}
