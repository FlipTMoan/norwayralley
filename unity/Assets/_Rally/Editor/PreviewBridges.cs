using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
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
    /// <c>in_car_space</c> (a leg, cable or bar 0.2–4.9 m over any road, the bridge's own deck, ramps and roads under it included, within its carriageway
    /// and shoulder). Per bridge also the deck's height against the survey in the middle and at the ends. Writes DIR/bridges.txt.
    /// <c>-previewBridgesOff</c>: decks graded and drawn as before (BridgeTable.On).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool bridgeSurvey;

        static void BridgeArgs(string[] args)
        {
            bridgeSurvey = Array.IndexOf(args, "-previewBridges") >= 0;
            BridgeTable.On = Array.IndexOf(args, "-previewBridgesOff") < 0;
        }

        static void BridgeAudit()
        {
            var sb = new StringBuilder(); int footRoad = 0, footHouse = 0, inSpace = 0, bridges = 0, feet = 0;
            var roads = world.Roads; var layer = game.BridgeLayer;
            if (layer != null)
                foreach (var (b, parts, deck, tiles) in layer.Shown())
                {
                    if (tiles == 0) continue;
                    bridges++;
                    Utm33 U(float2 p) => new Utm33(b.Origin.x + p.x, b.Origin.y + p.y);
                    string At(float2 p) { var ll = Proj.ToLatLon(U(p)); return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}"); }
                    void Space(float3 p, string what, ref bool hit)
                    {
                        if (hit) return;
                        foreach (var lay in new[] { RoadLayer.Ground, RoadLayer.Deck })
                            if (roads.Nearest(U(p.xz), 12, lay, out var h) && !h.Tunnel && h.Distance < h.Flat - 0.05 && p.y > h.RoadY + 0.4f && p.y < h.RoadY + 4.9f)
                            { hit = true; inSpace++; sb.AppendLine($"  in_car_space {b.Name}: {what} at {At(p.xz)}, {p.y - h.RoadY:0.0} m over way {h.Id}"); return; }
                    }
                    foreach (var (c, h, dir) in parts.Feet)
                    {
                        feet++; var n = new float2(-dir.y, dir.x); float g = world.BaseHeightAt(U(c.xz)); bool hit = false, road = false, house = false;
                        for (int i = -1; i <= 1; i++)
                            for (int j = -2; j <= 2; j++)
                            {
                                var p = c.xz + dir * (h.x * i) + n * (h.z * j / 2);
                                for (float y = c.y - h.y; y <= c.y + h.y; y += 1f) Space(new float3(p.x, y, p.y), "a leg", ref hit);
                                if (c.y - h.y > g + 1) continue;   // not at the ground
                                if (!road && roads.Nearest(U(p), 12, RoadLayer.Ground, out var r) && !r.Bridge && !r.Tunnel && r.Distance < r.Flat && c.y + h.y > r.RoadY + 0.3f)
                                { road = true; footRoad++; sb.AppendLine($"  foot_on_road {b.Name}: {At(p)} way {r.Id}, {r.Distance:0.0} m from its middle"); }
                                if (house) continue;
                                var set = world.BuildingsAt(U(p));
                                if (set != null) foreach (var x in set.Boxes)
                                {
                                    var d = (float2)(new double2(U(p).E, U(p).N) - x.Centre); float cs = math.sin(x.Yaw), sn = math.cos(x.Yaw);   // the long axis, yaw from north
                                    if (math.abs(d.x * cs + d.y * sn) < x.HalfLength && math.abs(-d.x * sn + d.y * cs) < x.HalfWidth) { house = true; footHouse++; sb.AppendLine($"  foot_in_house {b.Name}: {At(p)}"); break; }
                                }
                            }
                    }
                    foreach (var list in new[] { parts.Main, parts.Web })
                        foreach (var r in list) { bool hit = false; int n = (int)math.ceil(math.distance(r.A, r.B)); for (int i = 0; i <= n; i++) Space(math.lerp(r.A, r.B, (float)i / math.max(1, n)), "a cable or bar", ref hit); }
                    float D(float s) { deck(s, out _, out _, out float t, out _); return t - RoadConstants.DeckTop(b.RoadY(s)); }
                    sb.AppendLine(FormattableString.Invariant($"{b.Name}: {b.Kind}, {b.Length:0} m, {tiles} tiles, deck over the survey: {D(0):0.0} at the west end, {D(b.Length / 2):0.00} in the middle, {D(b.Length):0.0} at the east end"));
                }
            sb.Insert(0, $"bridges {bridges} feet {feet} foot_on_road {footRoad} foot_in_house {footHouse} in_car_space {inSpace}\n");
            File.WriteAllText(Path.Combine(outDir, "bridges.txt"), sb.ToString());
            Debug.Log("PreviewShots bridges: " + sb.ToString().TrimEnd());
        }
    }
}
