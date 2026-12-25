using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Gameplay;
using Rally.Presentation;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewBirds</c> (tasks/plan_20261217_birds.md; editor only, measuring): once the world has settled, every bird cell round
    /// the camera is planned and checked independently (on the ground inside a house, standing in water, off the drawn ground,
    /// perched with no tree, pigeons outside a city, sparrows where no houses are, white-tailed eagles inland, golden eagles where
    /// they have no chance: all must be 0), the counts per species, the CPU time of the layer's update and posing (and the draw calls
    /// of one frame) and its managed memory, written to DIR/birds.txt; then a wide shot and a close-up of the nearest bird of each
    /// species (40_birds_*). Use with <c>&amp;birds=N</c> in the query so a review spot has birds of every kind it can have.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool birdSurvey, birdNoShots;

        static void BirdArgs(string[] args) { birdSurvey = Array.IndexOf(args, "-previewBirds") >= 0; birdNoShots = Array.IndexOf(args, "-previewBirdsOnly") >= 0; }   // the second: the survey without the pictures

        static void BirdAudit()
        {
            var sb = new StringBuilder();
            var layer = game.Birds;
            string file = Path.Combine(outDir, "birds.txt");
            if (layer == null) { File.WriteAllText(file, "birds: layer off\n"); Finish(0); return; }
            cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
            float3 c = car.position;
            var utc = game.Sky != null ? game.Sky.Utc : DateTime.UtcNow;
            var local = OsloTime.ToLocal(utc);
            var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(c));
            var w = game.Sky != null ? game.Sky.Weather : default;
            var time = new BirdTime(local, (float)SunPosition.At(ll.Lat, ll.Lon, utc).Apparent, w.PrecipMmH, w.Fog);
            double sec = (utc - new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            var focus = FloatingOrigin.ToUtm(c);
            RunningAgainstFresh("at once", layer, focus, sec, local, sb);
            layer.Update(focus, sec, focus, 0f, timed: false);   // every ready cell now
            for (int i = 8 * layer.CellCount; i > 0; i--) layer.Update(focus, sec, focus, 0f, timed: false);   // and the layer's own look at what the map has changed since, as some seconds of driving give it
            RunningAgainstFresh("some seconds on", layer, focus, sec, local, sb);

            // independent checks against the tile world
            var tw = new TileBirdWorld(world);
            var groups = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
            layer.Groups(groups);
            var birds = new int[BirdRules.SpeciesCount]; var gcount = new int[BirdRules.SpeciesCount];
            var habitats = new int[7];
            int inHouse = 0, inWater = 0, offGround = 0, noTree = 0, pigeonOut = 0, sparrowOut = 0, gullInland = 0, offWater = 0, outOfSeason = 0, onRoad = 0, through = 0, waxwingNoLeaf = 0;
            var bad = new List<string>();
            foreach (var g in groups)
            {
                gcount[(int)g.species]++; birds[(int)g.species] += g.pos.Length; habitats[(int)g.habitat]++;
                if (g.species == BirdSpecies.Pigeon && g.habitat != BirdHabitat.City) pigeonOut++;
                if (g.species == BirdSpecies.Sparrow && !BirdRules.BuiltUp(g.site)) sparrowOut++;
                if (BirdRules.IsGull(g.species) && BirdRules.Rate(g.species, g.site, local) <= 0f) gullInland++;
                if (BirdRules.Rate(g.species, g.site, local) <= 0f) { outOfSeason++; bad.Add($"none here now: {g.species} at {BoatLL(new Utm33(g.anchor.x, g.anchor.y))}"); }
                for (int i = 0; i < g.pos.Length; i++)
                {
                    var p = new Utm33(g.pos[i].x, g.pos[i].y);
                    string where = BoatLL(p);
                    if (g.mode == BirdMode.Ground)
                    {
                        if (tw.InHouse(p, 0f)) { inHouse++; bad.Add($"in a house: {g.species} at {where}"); }
                        if (BirdRules.KeepsOffRoads(g.species) && tw.OnRoad(p)) { onRoad++; bad.Add($"on a road: {g.species} at {where}"); }
                        if (tw.Wet(p)) { inWater++; bad.Add($"in water: {g.species} at {where}"); }
                        float top = tw.Top(p);
                        if (!float.IsNaN(top) && math.abs(top - g.y[i]) > 0.15f) { offGround++; bad.Add(FormattableString.Invariant($"off the ground by {g.y[i] - top:0.00} m: {g.species} at {where}")); }
                    }
                    else if (g.mode == BirdMode.Perched && !tw.Tree(p, 6f, out _, out _, out _, out _)) { noTree++; bad.Add($"perched with no tree: {g.species} at {where}"); }
                    else if (g.mode == BirdMode.Perched && g.species == BirdSpecies.Waxwing && !tw.Tree(p, 6f, out _, out _, out _, out _, broadleaf: true)) { waxwingNoLeaf++; bad.Add($"waxwing not in a broadleaf tree at {where}"); }
                    else if (g.mode == BirdMode.Water && (!tw.OpenWater(p, out float surf, out bool sea) || math.abs(surf - g.y[i]) > 0.05f || (!sea && !BirdRules.FreshWater(g.species)) || (sea && BirdRules.LakeOnly(g.species))))
                    { offWater++; bad.Add($"not on open water: {g.species} at {where}"); }
                }
            }
            // flying: the lowest a flock gets on its loop against the ground, bridges and roofs there, every 3 degrees
            var loops = new List<(BirdSpecies species, double2 anchor, float anchorY, float radius, float height, float spread)>();
            layer.Loops(loops);
            foreach (var l in loops)
            {
                float low = l.anchorY + (BirdRules.OverWater(l.species) ? 0.4f : l.height - (BirdRules.Vee(l.species) ? 0.6f : l.spread > 0f ? 0.5f * l.spread + 0.5f : 3.5f)), worst = 0f;
                for (int i = 0; i < 120; i++)
                {
                    float a = i * math.PI / 60f;
                    var p = new Utm33(l.anchor.x + l.radius * math.sin(a), l.anchor.y + l.radius * math.cos(a));
                    foreach (float y in new[] { tw.Top(p), tw.Natural(p), tw.Roof(p) }) if (!float.IsNaN(y)) worst = math.max(worst, y - (BirdRules.OverWater(l.species) ? low + 1.6f : low));   // decks and roofs over the water
                    if (BirdRules.OverWater(l.species) && !tw.Wet(p)) worst = math.max(worst, 1f);   // terns and puffins, low: never over land
                }
                if (worst > 0.05f) { through++; bad.Add(FormattableString.Invariant($"flies {worst:0.0} m into something: {l.species} round {BoatLL(new Utm33(l.anchor.x, l.anchor.y))}")); }
            }
            var eagleList = new List<(long cx, long cy, EaglePlan plan, BirdSite site)>();
            layer.Eagles(eagleList);
            int eagleWrong = 0;
            foreach (var e in eagleList)
            {
                bool ok = e.plan.Species == BirdSpecies.WhiteTailedEagle ? BirdRules.SeaEagleChance(e.site) > 0f : BirdRules.GoldenEagleChance(e.site) > 0f;
                if (!ok) eagleWrong++;
            }

            // CPU and memory: the live layer, and a fresh one planned from nothing
            var sw = System.Diagnostics.Stopwatch.StartNew();
            const int frames = 300;
            for (int i = 0; i < frames; i++) { layer.Update(focus, sec + i / 60.0, focus, 0f); layer.Draw(c, sec + i / 60.0, time, draw: false); }
            double poseMs = sw.Elapsed.TotalMilliseconds / frames;
            layer.Draw(c, sec, time, cam);
            int drawn = layer.DrawnLast, batches = layer.BatchesLast;
            GC.Collect(); long m0 = GC.GetTotalMemory(true);
            var fresh = new BirdLayer(new TileBirdWorld(world)) { Density = layer.Density, Near = layer.Near };
            fresh.SetDate(local);
            sw.Restart();
            fresh.Update(focus, sec, focus, 0f, timed: false);
            double planMs = sw.Elapsed.TotalMilliseconds;
            fresh.Draw(c, sec, time, draw: false);
            long m1 = GC.GetTotalMemory(true);
            int cells = fresh.CellCount;
            fresh.Dispose();
            // every model built once more, timed one by one: the hitch when a species first appears
            long meshBytes = 0; double buildSum = 0, buildWorst = 0; string worstModel = ""; int over1 = 0;
            for (int k = 0; k < BirdRules.SpeciesCount; k++)
                for (int p = 0; p < BirdMesh.Poses; p++)
                {
                    sw.Restart();
                    var m = BirdMesh.Build((BirdSpecies)k, (BirdPose)p);
                    double ms = sw.Elapsed.TotalMilliseconds;
                    buildSum += ms; if (ms > 1.0) over1++;
                    if (ms > buildWorst) { buildWorst = ms; worstModel = $"{(BirdSpecies)k} {(BirdPose)p}"; }
                    meshBytes += m.vertexCount * 40L + m.GetIndexCount(0) * 2L; UnityEngine.Object.DestroyImmediate(m);
                }

            sb.AppendLine(FormattableString.Invariant($"birds at {ll.Lat:0.0000},{ll.Lon:0.0000}, {local:yyyy-MM-dd HH:mm} local, sun {time.SunDeg:0.0} deg, rain {time.PrecipMmH:0.0} mm/h, fog {time.Fog:0.00}, density x{layer.Density:0.#}, {(layer.Near ? "NEAR" : "FULL")}"));
            sb.AppendLine("layer: " + layer.Stats);
            sb.AppendLine($"cells {layer.CellCount}; habitats: city {habitats[0]}, town {habitats[1]}, farm {habitats[2]}, forest {habitats[3]}, open {habitats[4]}, mountain {habitats[5]}, water {habitats[6]} (groups)");
            for (int k = 0; k < BirdRules.SpeciesCount; k++) if (!BirdRules.Eagle((BirdSpecies)k) && !BirdRules.ModelOnly((BirdSpecies)k)) sb.AppendLine($"  {BirdRules.Name((BirdSpecies)k)}: {gcount[k]} groups, {birds[k]} birds");
            foreach (var e in eagleList) sb.AppendLine(FormattableString.Invariant($"  eagle: {BirdRules.Name(e.plan.Species)} in 2 km cell {e.cx},{e.cy} (sea {e.site.SeaM:0} m, ground {e.site.GroundM:0} m, relief {e.site.ReliefM:0} m, lat {e.site.Lat:0.00}){(e.plan.Pair ? ", a pair" : "")}"));
            sb.AppendLine($"survey: in_house {inHouse}, in_water {inWater}, off_ground {offGround}, perched_no_tree {noTree}, pigeon_outside_city {pigeonOut}, sparrow_not_built_up {sparrowOut}, gull_where_none {gullInland}, duck_or_gull_not_on_open_water {offWater}, not_here_or_not_now {outOfSeason}, new_species_on_road {onRoad}, flying_through {through} of {loops.Count}, waxwing_not_in_broadleaf {waxwingNoLeaf}, eagle_wrong_place {eagleWrong}");
            sb.AppendLine(FormattableString.Invariant($"cost: update+pose {poseMs:0.000} ms/frame (editor, {frames} frames), drawn {drawn} birds in {batches} draw calls; plan from nothing {planMs:0.0} ms for {cells} cells; managed {(m1 - m0) / 1024.0:0} KB for the planned cells; meshes {meshBytes / 1024.0:0.0} KB ({BirdRules.SpeciesCount * BirdMesh.Poses} when all are built); a model built in {buildSum / (BirdRules.SpeciesCount * BirdMesh.Poses):0.000} ms on average, worst {buildWorst:0.00} ms ({worstModel}), {over1} over 1 ms"));
            foreach (var b in bad) sb.AppendLine(b);
            File.WriteAllText(file, sb.ToString());
            Debug.Log("[birds] " + sb.ToString().Split('\n')[1] + " / " + sb.ToString().Split('\n')[sb.ToString().Split('\n').Length > 9 ? 2 : 1]);

            if (birdNoShots) { Finish(0); return; }
            // shots: a wide view, then the nearest bird of each species from close by
            if (blur == null && game.Style != null && game.Style.PostProfile != null && game.Style.PostProfile.TryGet<UnityEngine.Rendering.Universal.MotionBlur>(out var mb))
            { blur = mb; blurWasActive = mb.active; mb.active = false; }
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            if (rt == null) rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            shots.Enqueue(("01_chase", () => { }));
            shots.Enqueue(("01_chase_capture", () => { if (rig != null) rig.enabled = false; }));
            float2 fwd = math.normalizesafe(((float3)car.forward).xz);
            shots.Enqueue(("40_birds_wide", () => Look(c.xz - fwd * 8f, 3f, c.xz + fwd * 120f, 6f)));
            for (int k = 0; k < BirdRules.SpeciesCount; k++)
            {
                var sp = (BirdSpecies)k;
                if (BirdRules.Eagle(sp) || BirdRules.ModelOnly(sp)) continue;
                double best = double.MaxValue; double2 at = default; float atY = 0f; BirdMode mode = BirdMode.Ground;
                foreach (var g in groups)
                {
                    if (g.species != sp || g.mode == BirdMode.Flying || g.mode == BirdMode.Hovering || !BirdRules.Out(new BirdGroup { Species = sp, Wake = 0f }, time)) continue;
                    double d = math.distancesq(g.pos[0], new double2(focus.E, focus.N));
                    if (d < best) { best = d; at = g.pos[0]; atY = g.y[0]; mode = g.mode; }
                }
                if (best == double.MaxValue && BirdRules.KeepsOffRoads(sp) && loops.Exists(l => l.species == sp))   // only in the air: over to its loop, then beside a bird
                {
                    var l = loops.Find(q => q.species == sp);
                    float2 lxz = FloatingOrigin.ToWorldXZ(new Utm33(l.anchor.x, l.anchor.y));
                    float ly = l.anchorY + l.height;
                    shots.Enqueue(($"40_birds_{sp}_flock", () => { cam.transform.position = new Vector3(lxz.x, ly - l.height * 0.8f, lxz.y); cam.transform.rotation = Quaternion.LookRotation(new Vector3(0.5f, 0.4f, 0.5f)); }));
                    shots.Enqueue(($"40_birds_{sp}", () =>
                    {
                        if (!layer.DrawnAt(sp, out var m)) { Debug.Log($"[birds] {BirdRules.Name(sp)} not drawn"); return; }
                        Vector3 p = m.GetPosition(), go = m.MultiplyVector(Vector3.forward), to = p + go * (BirdLayer.Speed(sp) * 0.6f);   // where it is when the frame is read
                        cam.transform.position = to + Vector3.Cross(Vector3.up, go).normalized * math.max(2.5f, BirdRules.Span(sp) * 6f) + Vector3.down * 0.6f;
                        cam.transform.rotation = Quaternion.LookRotation(to - cam.transform.position, Vector3.up);
                    }));
                    continue;
                }
                if (best == double.MaxValue) { Debug.Log($"[birds] no {BirdRules.Name(sp)} to shoot"); continue; }
                float2 axz = FloatingOrigin.ToWorldXZ(new Utm33(at.x, at.y));
                float dist = math.max(1.6f, BirdRules.Length(sp) * 9f);
                float2 from = ClearView(tw, axz, dist);
                float y = atY;
                if (BirdRules.KeepsOffRoads(sp))   // as the driver sees it: from 15 m, 1.4 m over the ground, no zoom
                {
                    float2 off = ClearView(tw, axz, 15f);
                    shots.Enqueue(($"41_birds_{sp}_15m", () =>
                    {
                        var p = new Vector3(off.x, math.max(world.HeightAt(off), y - 8f) + 1.4f, off.y);
                        cam.transform.position = p;
                        cam.transform.rotation = Quaternion.LookRotation(new Vector3(axz.x, y, axz.y) - p, Vector3.up);
                    }));
                }
                shots.Enqueue(($"40_birds_{sp}", () =>
                {
                    float eye = math.max(world.HeightAt(from) + 0.5f, y + (mode == BirdMode.Perched ? -0.3f : 0.8f));
                    var p = new Vector3(from.x, eye, from.y);
                    cam.transform.position = p;
                    cam.transform.rotation = Quaternion.LookRotation(new Vector3(axz.x, y + BirdRules.Length(sp) * 0.3f, axz.y) - p, Vector3.up);
                }));
            }
            if (eagleList.Count > 0)
                shots.Enqueue(("40_birds_eagle", () =>
                {
                    // from 35 m below and beside the eagle where it was drawn last frame (it moves ~7 m before the frame is read)
                    if (layer.EaglesDrawn.Count == 0) { Debug.Log("[birds] no eagle within reach for the shot"); return; }
                    var e = layer.EaglesDrawn[0];
                    var p = new Vector3(e.x - 25f, e.y - 18f, e.z - 25f);
                    cam.transform.position = p;
                    cam.transform.rotation = Quaternion.LookRotation(new Vector3(e.x, e.y, e.z) - p, Vector3.up);
                }));
            if (eagleList.Count > 0)   // as the driver sees it: from the ground 80 m to its side, and the same through a 6x glass (last: the field of view stays)
                foreach (bool glass in new[] { false, true })
                    shots.Enqueue((glass ? "41_birds_eagle_ground_6x" : "41_birds_eagle_ground", () =>
                    {
                        if (layer.EaglesDrawn.Count == 0) return;
                        var e = layer.EaglesDrawn[0]; var xz = new float2(e.x - 56f, e.z - 56f);
                        var p = new Vector3(xz.x, world.HeightAt(xz) + 1.4f, xz.y);
                        cam.transform.position = p;
                        cam.transform.rotation = Quaternion.LookRotation(new Vector3(e.x, e.y, e.z) - p, Vector3.up);
                        if (glass) cam.fieldOfView = 10f;
                    }));
            step = 2;
        }

        /// <summary>
        /// What the running game has planned, against a layer planned from nothing now that the map is in: groups only in the one or the other by species, eagles, and which facts of the cells' sites differ.
        /// The difference should be 0; what is missing in the running game was hidden by facts read before their part of the map was in.
        /// </summary>
        static void RunningAgainstFresh(string when, BirdLayer layer, Utm33 focus, double sec, DateTime local, StringBuilder sb)
        {
            var fresh = new BirdLayer(new TileBirdWorld(world)) { Density = layer.Density, Near = layer.Near, ReserveAt = layer.ReserveAt };
            fresh.SetDate(local); fresh.Update(focus, sec, focus, 0f, timed: false);
            Dictionary<(long, long), BirdSite> a = new Dictionary<(long, long), BirdSite>(), b = new Dictionary<(long, long), BirdSite>(); layer.Sites(a); fresh.Sites(b);
            var shared = new HashSet<(double, double)>();   // the cells in both, by their middle: a group belongs to its cell, also when its tree stands in the next
            int both = 0, sea = 0, water = 0, ground = 0, houses = 0, cover = 0, shape = 0, other = 0;
            foreach (var (k, s) in b)
            {
                if (!a.TryGetValue(k, out var r)) continue;
                both++; shared.Add((s.Lat, s.Lon));
                if (r.SeaM != s.SeaM) sea++;
                if (r.WaterShare != s.WaterShare || r.SeaShare != s.SeaShare || r.Water != s.Water) water++;
                if (math.abs(r.GroundM - s.GroundM) > 0.01f) ground++;
                if (r.Houses != s.Houses || r.HousesAround != s.HousesAround || r.BuiltShare != s.BuiltShare) houses++;
                if (r.Forest != s.Forest || r.Field != s.Field || r.TreeLineM != s.TreeLineM) cover++;
                if (r.SteepM != s.SteepM || r.DropM != s.DropM) shape++;
                if (r.Reserve != s.Reserve) other++;
            }
            var count = new SortedDictionary<string, (int run, int fresh)>(StringComparer.Ordinal);
            void Add(string name, int run, int now) { count.TryGetValue(name, out var c); count[name] = (c.run + run, c.fresh + now); }
            var l = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
            layer.Groups(l); foreach (var g in l) if (shared.Contains((g.site.Lat, g.site.Lon))) Add(BirdRules.Name(g.species), 1, 0);
            l.Clear(); fresh.Groups(l); foreach (var g in l) if (shared.Contains((g.site.Lat, g.site.Lon))) Add(BirdRules.Name(g.species), 0, 1);
            var e = new List<(long cx, long cy, EaglePlan plan, BirdSite site)>();
            layer.Eagles(e); foreach (var x in e) Add(BirdRules.Name(x.plan.Species), 1, 0);
            e.Clear(); fresh.Eagles(e); foreach (var x in e) Add(BirdRules.Name(x.plan.Species), 0, 1);
            fresh.Dispose();
            int apart = 0; var text = new StringBuilder();
            foreach (var (name, (run, now)) in count) if (run != now) { apart += math.abs(run - now); text.Append($"; {name} {run} of {now}"); }
            sb.AppendLine($"running against fresh, {when}: {both} cells in both, {apart} groups apart{text}; sites that differ by sea {sea}, water {water}, ground {ground}, houses {houses}, cover {cover}, shape {shape}, reserve {other}");
        }

        /// <summary>A camera place <paramref name="dist"/> m from a bird with no tree or house between, the sun behind it where it can be.</summary>
        static float2 ClearView(TileBirdWorld tw, float2 bird, float dist)
        {
            float2 sun = RenderSettings.sun != null ? math.normalizesafe(((float3)RenderSettings.sun.transform.forward).xz, new float2(0, 1)) : new float2(0, 1);
            float2 best = bird - sun * dist; float score = float.MinValue;
            for (int i = 0; i < 24; i++)
            {
                float a = i * math.PI / 12f;
                float2 d = new float2(math.sin(a), math.cos(a));
                float s = -math.dot(d, sun);
                for (float r = math.min(4.5f, dist); r <= dist + 0.1f; r += 1.5f)
                {
                    var p = FloatingOrigin.ToUtm(bird + d * r);
                    if (tw.InHouse(p, 1f)) s -= 3f;
                    if (dist > 5f && tw.Tree(p, 3f, out _, out _, out _, out _)) s -= 1f;
                }
                if (s > score) { score = s; best = bird + d * dist; }
            }
            return best;
        }
    }
}
