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
        static bool birdSurvey;

        static void BirdArgs(string[] args) => birdSurvey = Array.IndexOf(args, "-previewBirds") >= 0;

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
            layer.Update(focus, sec, focus, 0f, timed: false);   // every ready cell now

            // independent checks against the tile world
            var tw = new TileBirdWorld(world);
            var groups = new List<(BirdSpecies species, BirdMode mode, double2 anchor, BirdHabitat habitat, BirdSite site, double2[] pos, float[] y)>();
            layer.Groups(groups);
            var birds = new int[BirdRules.SpeciesCount]; var gcount = new int[BirdRules.SpeciesCount];
            var habitats = new int[7];
            int inHouse = 0, inWater = 0, offGround = 0, noTree = 0, pigeonOut = 0, sparrowOut = 0, gullInland = 0, offWater = 0, outOfSeason = 0;
            var bad = new List<string>();
            foreach (var g in groups)
            {
                gcount[(int)g.species]++; birds[(int)g.species] += g.pos.Length; habitats[(int)g.habitat]++;
                if (g.species == BirdSpecies.Pigeon && g.habitat != BirdHabitat.City) pigeonOut++;
                if (g.species == BirdSpecies.Sparrow && !BirdRules.BuiltUp(g.site)) sparrowOut++;
                if (g.species == BirdSpecies.Gull && BirdRules.Rate(BirdSpecies.Gull, g.site, local) <= 0f) gullInland++;
                if (!BirdRules.InSeason(g.species, local)) outOfSeason++;
                for (int i = 0; i < g.pos.Length; i++)
                {
                    var p = new Utm33(g.pos[i].x, g.pos[i].y);
                    string where = BoatLL(p);
                    if (g.mode == BirdMode.Ground)
                    {
                        if (tw.InHouse(p, 0f)) { inHouse++; bad.Add($"in a house: {g.species} at {where}"); }
                        if (tw.Wet(p)) { inWater++; bad.Add($"in water: {g.species} at {where}"); }
                        float top = tw.Top(p);
                        if (!float.IsNaN(top) && math.abs(top - g.y[i]) > 0.15f) { offGround++; bad.Add(FormattableString.Invariant($"off the ground by {g.y[i] - top:0.00} m: {g.species} at {where}")); }
                    }
                    else if (g.mode == BirdMode.Perched && !tw.Tree(p, 6f, out _, out _, out _, out _)) { noTree++; bad.Add($"perched with no tree: {g.species} at {where}"); }
                    else if (g.mode == BirdMode.Water && (!tw.OpenWater(p, out float surf, out bool sea) || math.abs(surf - g.y[i]) > 0.05f || (!sea && g.species != BirdSpecies.Mallard)))
                    { offWater++; bad.Add($"not on open water: {g.species} at {where}"); }
                }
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
            long meshBytes = 0;
            for (int k = 0; k < BirdRules.SpeciesCount; k++) for (int p = 0; p < 4; p++) { var m = BirdMesh.Build((BirdSpecies)k, (BirdPose)p); meshBytes += m.vertexCount * 40L + m.GetIndexCount(0) * 2L; UnityEngine.Object.DestroyImmediate(m); }

            sb.AppendLine(FormattableString.Invariant($"birds at {ll.Lat:0.0000},{ll.Lon:0.0000}, {local:yyyy-MM-dd HH:mm} local, sun {time.SunDeg:0.0} deg, rain {time.PrecipMmH:0.0} mm/h, fog {time.Fog:0.00}, density x{layer.Density:0.#}, {(layer.Near ? "NEAR" : "FULL")}"));
            sb.AppendLine("layer: " + layer.Stats);
            sb.AppendLine($"cells {layer.CellCount}; habitats: city {habitats[0]}, town {habitats[1]}, farm {habitats[2]}, forest {habitats[3]}, open {habitats[4]}, mountain {habitats[5]}, water {habitats[6]} (groups)");
            for (int k = 0; k < BirdRules.SpeciesCount; k++) if (!BirdRules.Eagle((BirdSpecies)k)) sb.AppendLine($"  {BirdRules.Name((BirdSpecies)k)}: {gcount[k]} groups, {birds[k]} birds");
            foreach (var e in eagleList) sb.AppendLine(FormattableString.Invariant($"  eagle: {BirdRules.Name(e.plan.Species)} in 2 km cell {e.cx},{e.cy} (sea {e.site.SeaM:0} m, ground {e.site.GroundM:0} m, relief {e.site.ReliefM:0} m, lat {e.site.Lat:0.00}){(e.plan.Pair ? ", a pair" : "")}"));
            sb.AppendLine($"survey: in_house {inHouse}, in_water {inWater}, off_ground {offGround}, perched_no_tree {noTree}, pigeon_outside_city {pigeonOut}, sparrow_not_built_up {sparrowOut}, gull_where_none {gullInland}, duck_or_gull_not_on_open_water {offWater}, out_of_season {outOfSeason}, eagle_wrong_place {eagleWrong}");
            sb.AppendLine(FormattableString.Invariant($"cost: update+pose {poseMs:0.000} ms/frame (editor, {frames} frames), drawn {drawn} birds in {batches} draw calls; plan from nothing {planMs:0.0} ms for {cells} cells; managed {(m1 - m0) / 1024.0:0} KB for the planned cells; meshes {meshBytes / 1024.0:0.0} KB ({BirdRules.SpeciesCount * 4} when all are built)"));
            foreach (var b in bad) sb.AppendLine(b);
            File.WriteAllText(file, sb.ToString());
            Debug.Log("[birds] " + sb.ToString().Split('\n')[1] + " / " + sb.ToString().Split('\n')[sb.ToString().Split('\n').Length > 9 ? 2 : 1]);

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
                if (BirdRules.Eagle(sp)) continue;
                double best = double.MaxValue; double2 at = default; float atY = 0f; BirdMode mode = BirdMode.Ground;
                foreach (var g in groups)
                {
                    if (g.species != sp || g.mode == BirdMode.Flying || g.mode == BirdMode.Hovering || !BirdRules.Out(new BirdGroup { Species = sp, Wake = 0f }, time)) continue;
                    double d = math.distancesq(g.pos[0], new double2(focus.E, focus.N));
                    if (d < best) { best = d; at = g.pos[0]; atY = g.y[0]; mode = g.mode; }
                }
                if (best == double.MaxValue) { Debug.Log($"[birds] no {BirdRules.Name(sp)} to shoot"); continue; }
                float2 axz = FloatingOrigin.ToWorldXZ(new Utm33(at.x, at.y));
                float dist = math.max(1.6f, BirdRules.Length(sp) * 9f);
                float2 from = axz - math.normalizesafe(axz - c.xz, new float2(0, 1)) * dist;
                float y = atY;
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
            step = 2;
        }
    }
}
