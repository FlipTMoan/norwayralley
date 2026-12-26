using System;
using System.Collections.Generic;
using System.Globalization;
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
    /// <c>-previewFarm "2026-04-28T14:00;2026-06-10T13:00"</c> (tasks/plan_20261225_farm_life.md; editor only): the farms round the car at each local time.
    /// Once: every planned pasture and field within reach is checked independently against the drawn world (on a road's band, in a house, in water, overlapping, trees in
    /// a field: all must be 0). At each time: the animals (outside their fence, off the drawn ground: 0), what the fields are at, and pictures: from the nearest road to the
    /// nearest pasture with animals and to the nearest field at work, and close to each. DIR/farm.txt and 45_farm_*.
    /// </summary>
    public static partial class PreviewShots
    {
        static string farmTimes;
        static readonly StringBuilder farmText = new StringBuilder();

        static void FarmArgs(string[] args) => farmTimes = Arg(args, "-previewFarm");

        static bool FarmInHouse(double2 p)
        {
            var set = world.BuildingsAt(new Utm33(p.x, p.y));
            if (set == null) return false;
            foreach (var b in set.Boxes)
            {
                double2 d = p - b.Centre; float s = math.sin(b.Yaw), c = math.cos(b.Yaw);
                if (math.abs(d.x * s + d.y * c) < b.HalfLength && math.abs(d.x * c - d.y * s) < b.HalfWidth) return true;
            }
            return false;
        }

        static void FarmAudit()
        {
            cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform;
            float3 c = car.position; var farms = game.Farms;
            farmText.Clear();
            if (farms == null) { File.WriteAllText(Path.Combine(outDir, "farm.txt"), "farms: layer off\n"); Finish(0); return; }
            farms.BuildAll(c);
            int onRoad = 0, inHouse = 0, inWater = 0, overlap = 0, trees = 0, pads = 0, fields = 0, points = 0; var bad = new List<string>();
            using var hits = new Unity.Collections.NativeList<TreeHit>(64, Unity.Collections.Allocator.Persistent);
            void Check(string what, double2 p, Func<double2, bool> other)
            {
                var u = new Utm33(p.x, p.y); points++;
                string where = what + " at " + BoatLL(u);
                if (!FarmLayer.ClearOfRoads(world.Roads, p, 0.5f)) { onRoad++; bad.Add("on a road: " + where); }
                if (FarmInHouse(p)) { inHouse++; bad.Add("in a house: " + where); }
                if (world.BaseHeightAt(u) < 0.1f || world.WaterAt(FloatingOrigin.ToWorldXZ(u)).Depth > 0.05f) { inWater++; bad.Add("in water: " + where); }
                if (other(p)) { overlap++; bad.Add("overlaps: " + where); }
            }
            var reach = new List<Paddock>(); var near = new List<FarmField>();
            var o = FloatingOrigin.ToUtm(c); var eye = new double2(o.E, o.N);
            foreach (var t in farms.Tiles)
            {
                foreach (var p in t.Paddocks) if (math.distance(p.Centre, eye) < 900 && world.IsLoaded(FloatingOrigin.ToWorldXZ(new Utm33(p.Centre.x, p.Centre.y)))) reach.Add(p);
                foreach (var f in t.Fields) if (math.distance(f.Origin, eye) < 900 && world.IsLoaded(FloatingOrigin.ToWorldXZ(new Utm33(f.Origin.x, f.Origin.y)))) near.Add(f);
            }
            foreach (var p in reach)
            {
                pads++;
                for (int k = 0; k < 4; k++) for (int s = 0; s < 14; s++) Check("pasture", math.lerp(p.Corners[k], p.Corners[(k + 1) & 3], s / 14.0), q => near.Exists(f => f.Inside(q) > 0f));
            }
            foreach (var f in near)
            {
                fields++;
                for (int i = 0; i < FarmField.Rows; i += 2) for (float s = 0; s <= 1f; s += 0.1f) Check("field", f.At(math.lerp(f.Ends[i].x, f.Ends[i].y, s), f.VMin + i * f.VStep), q => near.Exists(g => g != f && g.Inside(q) > 0f));
                hits.Clear(); world.Trees.Query(FloatingOrigin.ToWorldXZ(new Utm33(f.Origin.x, f.Origin.y)), f.Reach, hits);
                foreach (var h in hits) if (f.Inside(new double2(h.Position.x, h.Position.y)) > 0f) { trees++; bad.Add("tree in a field at " + BoatLL(new Utm33(h.Position.x, h.Position.y))); }
            }
            farmText.AppendLine($"survey: {pads} pastures, {fields} fields within 900 m, {points} points: on a road {onRoad}, in a house {inHouse}, in water {inWater}, overlaps {overlap}, trees in fields {trees}");
            near.Sort((a, b) => math.distance(a.Origin, eye).CompareTo(math.distance(b.Origin, eye)));
            var ll = Proj.ToLatLon(o); Rally.Geo.Bioclimate.At(o, out _, out var section); bool coastal = section == Rally.Geo.BioSection.O2 || section == Rally.Geo.BioSection.O3;
            for (int i = 0; i < math.min(near.Count, 14); i++)   // what the nearest fields do this year: to choose the times
            {
                var f = near[i]; var y = new FieldYear(f.Id, f.Crop, OsloTime.ToLocal(game.Sky.Utc).Year, ll.Lat, f.Height, coastal, job => new FieldPath(f, job).Seconds);
                farmText.Append(FormattableString.Invariant($"  field {i} at {math.distance(f.Origin, eye):0} m, {f.Crop}, {f.AreaM2 / 1e4:0.0} ha:"));
                foreach (var w in y.Works) farmText.Append(FormattableString.Invariant($" {w.Job} {w.Day.AddHours(w.Hours.x + w.Delay):MM-dd HH:mm} to {w.Done:MM-dd HH:mm};"));
                farmText.AppendLine();
            }
            for (int i = 0; i < math.min(bad.Count, 60); i++) farmText.AppendLine("  " + bad[i]);
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            if (rt == null) rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            if (blur == null && game.Style != null && game.Style.PostProfile != null && game.Style.PostProfile.TryGet<UnityEngine.Rendering.Universal.MotionBlur>(out var mb)) { blur = mb; blurWasActive = mb.active; mb.active = false; }
            shots.Clear();
            shots.Enqueue(("01_chase", (Action)(() => { })));
            foreach (var spec in farmTimes.Split(';'))
            {
                var t = TimeChoice.Parse(spec.Trim()); string n = DateTime.ParseExact(spec.Trim(), "yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture).ToString("MMdd_HHmm");
                shots.Enqueue(("skip_time", (Action)(() => { if (rig != null) rig.enabled = false; game.Sky.Choose(t.Value); Look(c.xz, 3f, c.xz + ((float3)car.forward).xz * 100f, 2f); })));
                for (int k = 0; k < 14; k++) shots.Enqueue(("skip_settle", (Action)(() => Look(c.xz, 3f, c.xz + ((float3)car.forward).xz * 100f, 2f))));   // the season eases in
                shots.Enqueue(($"45_farm_{n}_0_start", (Action)(() => FarmAt(n))));
                foreach (var (name, pose) in FarmPoses(c)) shots.Enqueue(($"45_farm_{n}_{name}", pose));
            }
            shots.Enqueue(("skip_done", (Action)(() => File.WriteAllText(Path.Combine(outDir, "farm.txt"), farmText.ToString()))));
            step = 2;
        }

        /// <summary>The survey of a moment: the animals inside their fences and on the ground.</summary>
        static void FarmAt(string name)
        {
            int n = 0, outside = 0, off = 0;
            if (game.Livestock != null)
                foreach (var (at, herd) in game.Livestock.Shown())
                {
                    n++; bool inside = false;
                    foreach (var p in game.Farms.Shown) if (p.Id == herd.Id && p.Inside(at) > 1f) inside = true;
                    if (!inside) outside++;
                    if (world.WaterAt(FloatingOrigin.ToWorldXZ(new Utm33(at.x, at.y))).Depth > 0.05f || !FarmLayer.ClearOfRoads(world.Roads, at, 1f)) off++;
                }
            foreach (var (f, job, at, _) in game.Farms.AtWork()) if (f.Inside(at) < 0f || !FarmLayer.ClearOfRoads(world.Roads, at, 2f)) { off++; farmText.AppendLine($"  the {job} is out of its field"); }
            farmText.AppendLine($"{name}: {n} animals of {game.Livestock?.Herds ?? 0} herds, {game.Farms.Fences} fences; outside the fence {outside}, in water or on a road {off}; {game.Farms.Report()}");
        }

        /// <summary>A place on the nearest road with a view of a point, 1.5 m up.</summary>
        static float2 FromRoad(double2 at)
        {
            var u = new Utm33(at.x, at.y);
            return world.Roads.Nearest(u, 400, RoadLayer.Ground, out var hit) ? FloatingOrigin.ToWorldXZ(new Utm33(hit.Point.x, hit.Point.y)) : FloatingOrigin.ToWorldXZ(u) + 60f;
        }

        static IEnumerable<(string, Action)> FarmPoses(float3 c)
        {
            var o = FloatingOrigin.ToUtm(c); var eye = new double2(o.E, o.N);
            float2 W(double2 p) => FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
            Paddock Pasture(int k, bool? horses)
            {
                var l = new List<Paddock>(game.Farms.Shown);
                l.RemoveAll(p => horses.HasValue && (p.Kind == FarmAnimal.Horses) != horses.Value);
                l.Sort((a, b) => math.distance(a.Centre, eye).CompareTo(math.distance(b.Centre, eye)));
                return l.Count > k ? l[k] : null;
            }
            for (int k = 0; k < 2; k++)
            {
                int i = k;
                (FarmField f, FarmJob job, double2 at, FieldState state)? Working()
                {
                    var l = new List<(FarmField f, FarmJob job, double2 at, FieldState state)>(game.Farms.AtWork());
                    l.Sort((a, b) => math.distance(a.at, eye).CompareTo(math.distance(b.at, eye)));
                    return l.Count > i ? l[i] : ((FarmField, FarmJob, double2, FieldState)?)null;
                }
                yield return ($"work{i}_road", () => { var w = Working(); if (w != null) Look(FromRoad(w.Value.f.Origin), 2.6f, W(math.lerp(w.Value.f.Origin, w.Value.at, 0.6)), 0.5f); });
                yield return ($"work{i}_near", () => { var w = Working(); if (w == null) return; float2 a = W(w.Value.at), r = FromRoad(w.Value.at); var d = math.normalizesafe(r - a, new float2(1, 0)); Look(a + (d + 0.5f * new float2(-d.y, d.x)) * 17f, 2.2f, a, 1.2f); });
                yield return ($"work{i}_air", () => { var w = Working(); if (w == null) return; var f = w.Value.f; Look(W(f.At(0, f.VMin - 60f)), 38f, W(f.Origin), 0f); });
            }
            yield return ("fields_road", () =>
            {
                double2 at = eye; double best = 1e9; foreach (var (f, st) in game.Farms.Drawn()) if (st.Job == FarmJob.None && math.distance(f.Origin, eye) < best) { best = math.distance(f.Origin, eye); at = f.Origin; }
                if (best < 1e9) Look(FromRoad(at), 2.6f, W(at), 0.3f);
            });
            for (int k = 0; k < 2; k++)
            {
                bool horses = k == 1;
                yield return ($"{(horses ? "horses" : "cattle")}_road", () => { var p = Pasture(0, horses); if (p != null) Look(FromRoad(p.Centre), 2.6f, W(p.Centre), 0.8f); });
                yield return ($"{(horses ? "horses" : "cattle")}_near", () =>
                {
                    var p = Pasture(0, horses); if (p == null) return;
                    double2 at = p.Centre; double best = 1e9; foreach (var (q, h) in game.Livestock.Shown()) if (h.Id == p.Id && math.distance(q, p.Centre) < best) { best = math.distance(q, p.Centre); at = q; }
                    float2 a = W(at), r = FromRoad(at); Look(a + math.normalizesafe(r - a, new float2(1, 0)) * 11f, 1.6f, a, 0.9f);
                });
            }
        }
    }
}
