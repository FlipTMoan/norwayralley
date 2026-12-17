using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewSports [RADIUS]</c> (2026-12-17, tasks/plan_20261217_sports_areas.md): the sports-area survey round the start. Every sports area of
    /// the loaded tiles' map features within RADIUS (default <see cref="SportsLayer.BuildRadius"/>) that the rules draw must be drawn
    /// (<c>missing</c> = 0) and none may lie on a drivable road's band (<c>on_road</c>: drawn ground sampled every metre against
    /// <see cref="SportsLayer.OnRoad"/>; props by their roots) = 0. Also: the flatness of the drawn ground under each area (height range over
    /// a 2 m grid), the layer's memory, and the areas the rules leave out with their reason. Writes DIR/sports.txt.
    /// <c>-previewSportsOff</c> switches the layer off (the "before" shots and counts).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool sportsSurvey;
        static float sportsRadius;

        static void SportsArgs(string[] args)
        {
            sportsSurvey = System.Array.IndexOf(args, "-previewSports") >= 0;
            sportsRadius = float.TryParse(Arg(args, "-previewSports"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var r) ? r : SportsLayer.BuildRadius;
            if (System.Array.IndexOf(args, "-previewSportsOff") >= 0) SportsLayer.Enabled = false;
            SportsLayer.KeepDrawn = sportsSurvey;
        }

        static void SportsAudit()
        {
            var sb = new StringBuilder();
            var layer = game.Sports;
            var cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            var focus = FloatingOrigin.ToUtm((float3)cam.transform.position);
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            if (car != null) focus = FloatingOrigin.ToUtm(car.State.Pos);
            if (layer == null)
            {
                // the layer is off (-previewSportsOff): count what would have been drawn, every one of them missing
                int n = 0;
                var seen = new HashSet<long>();
                for (int j = -1; j <= 1; j++)
                    for (int i = -1; i <= 1; i++)
                    {
                        var fs = world.FeaturesAt(focus + new double2(i * TileScheduler.CoarseSize * 0.5, j * TileScheduler.CoarseSize * 0.5));
                        if (fs == null) continue;
                        foreach (var a in fs.Sports)
                        {
                            if (!seen.Add(SportsLayer.Key(a))) continue;
                            var f = SportsRules.Frame(a.Outer);
                            if (math.distance(f.Centre, new double2(focus.E, focus.N)) > sportsRadius) continue;
                            if (SportsRules.Look(a).Drawn) n++;
                        }
                    }
                sb.AppendLine($"sports layer OFF: areas_in_data {n} drawn 0 missing {n} on_road 0");
                File.WriteAllText(Path.Combine(outDir, "sports.txt"), sb.ToString());
                Debug.Log("PreviewShots sports: " + sb.ToString().TrimEnd());
                return;
            }
            layer.Update(focus, timed: false);   // build everything in reach now
            int expected = 0, missing = 0, onRoadAreas = 0, propsOnRoad = 0, steep = 0, notDrawn = 0, masts = 0, litMasts = 0, mastsOnRoad = 0, stands = 0, boards = 0;
            int holes = 0; double holeM2 = 0;
            double onRoadM2 = 0, drawnM2 = 0, cutM2 = 0, worstRange = 0;
            var lines = new List<string>();
            var reasons = new Dictionary<string, int>();
            foreach (var kv in layer.Known)
            {
                var a = kv.Value;
                var (f, l, area) = layer.FrameOf(a);
                double d = math.distance(f.Centre, new double2(focus.E, focus.N));
                if (d > sportsRadius) continue;
                string label = $"{a.Leisure ?? "ice"} {(a.Relation ? "r" : "w")}{a.Id} {a.Name ?? ""} sport={a.Sport} surface={a.Surface} {area:0} m2, {l}";
                if (!l.Drawn)
                {
                    notDrawn++;
                    string why = a.Leisure == "stadium" ? "stadium outline round its areas / no surface" : area > SportsLayer.MaxArea ? "larger than MaxArea" : "rules";
                    reasons[why] = reasons.TryGetValue(why, out var c0) ? c0 + 1 : 1;
                    continue;
                }
                expected++;
                if (!layer.BuiltAreas.TryGetValue(kv.Key, out var b) || (b.Ground == null && b.Stats.Outline - b.Stats.Cut > 1.0))
                {
                    missing++; lines.Add("MISSING " + label); continue;
                }
                drawnM2 += b.Stats.Drawn; cutM2 += b.Stats.Cut;
                masts += b.Masts; litMasts += b.LitMasts; mastsOnRoad += b.MastsOnRoad; stands += b.Stands; boards += b.BoardPieces;
                // drawn ground against the roads' bands, every metre; flatness on a 2 m grid
                double m2 = 0; float lo = float.MaxValue, hi = float.MinValue;
                var bb = b.DrawnBox;
                {
                    int iy = 0;
                    for (double y = bb.y + 0.5; y < bb.w; y += 1, iy++)
                    {
                        int ix = 0;
                        for (double x = bb.x + 0.5; x < bb.z; x += 1, ix++)
                        {
                            var p = new double2(x, y);
                            if (!b.DrawnContains(p)) continue;
                            if (layer.OnRoad(p, 0f)) m2 += 1;
                            if (ix % 2 == 0 && iy % 2 == 0)
                            {
                                float h = world.CarvedHeightAt(new Utm33(p.x, p.y));
                                if (!float.IsNaN(h) && h != 0f) { lo = math.min(lo, h); hi = math.max(hi, h); }
                            }
                        }
                    }
                }
                if (b.Roots != null) foreach (var r in b.Roots) if (layer.OnRoad(r, 0f)) { propsOnRoad++; lines.Add($"PROP_ON_ROAD {r.x:0.0},{r.y:0.0} " + label); }
                if (b.Stats.Drawn - b.Stats.Meshed > 2.0) { holes++; holeM2 += b.Stats.Drawn - b.Stats.Meshed; lines.Add(System.FormattableString.Invariant($"HOLES {b.Stats.Drawn - b.Stats.Meshed:0} m2 in {b.Stats.FailedCells} cells {label}")); }
                if (m2 > 0) { onRoadAreas++; onRoadM2 += m2; lines.Add($"ON_ROAD {m2:0} m2 " + label); }
                float range = hi >= lo ? hi - lo : 0f;
                worstRange = math.max(worstRange, range);
                if (range > 1.5f) { steep++; lines.Add($"UNEVEN {range:0.0} m " + label); }
                lines.Add(System.FormattableString.Invariant($"drawn {b.Stats.Drawn:0} of {b.Stats.Outline:0} m2 (cut {b.Stats.Cut:0}), {b.Stats.Vertices} verts, masts {b.Masts}+{b.LitMasts} lit (on road {b.MastsOnRoad}), stand {b.Stands}, boards {b.BoardPieces}, ground range {range:0.0} m, {d:0} m away: {label}"));
            }
            var mem = layer.Memory();
            sb.AppendLine(System.FormattableString.Invariant(
                $"sports: areas_in_reach {expected} drawn {expected - missing} missing {missing} on_road {onRoadAreas} ({onRoadM2:0} m2) props_on_road {propsOnRoad} untriangulated {holes} ({holeM2:0} m2) uneven_over_1.5m {steep} (worst {worstRange:0.0} m) not_drawn {notDrawn}"));
            sb.AppendLine(System.FormattableString.Invariant($"drawn {drawnM2:0} m2, road cut {cutM2:0} m2, masts mapped {masts} lit-rule {litMasts} dropped on road {mastsOnRoad}, stands {stands}, board pieces {boards}"));
            sb.AppendLine(System.FormattableString.Invariant($"memory: {mem.areas} areas built, ground {mem.groundVerts} verts, props {mem.propVerts} verts, ~{mem.bytes / 1024.0:0} KB GPU"));
            foreach (var r in reasons) sb.AppendLine($"not drawn ({r.Key}): {r.Value}");
            foreach (var s in lines) sb.AppendLine(s);
            File.WriteAllText(Path.Combine(outDir, "sports.txt"), sb.ToString());
            Debug.Log("PreviewShots sports: " + sb.ToString().Split('\n')[0] + " | " + sb.ToString().Split('\n')[1] + " | " + sb.ToString().Split('\n')[2]);
        }
    }
}
