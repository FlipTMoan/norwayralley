using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewCemetery</c> (tasks/plan_20261217_cemeteries.md; editor only, measuring): once the world has settled, every cemetery
    /// (World/Scenery/Cemeteries) whose box lies within <see cref="CemeteryRadius"/> of the car: its headstones built cell by cell as the
    /// scenery layer builds them (SceneryBuilder over the game's TileSceneryWorld), its trees from the tree index (inside the outline:
    /// the placed avenues and anything else standing there), each checked on its own against the drawn roads and shoulders
    /// (carriageway + shoulder), the mapped path strips and the house boxes. Stones or trees on a road, a path or in a house must be 0;
    /// a stone outside the outline too. Also the stones the layer holds and draws now, and their memory. Writes DIR/cemetery.txt;
    /// then the usual shots (-previewPoses / -previewLook).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool cemeterySurvey;
        const float CemeteryRadius = 1500f;

        static string CemLL(double2 p) { var ll = Proj.ToLatLon(new Utm33(p.x, p.y)); return FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}"); }

        static void CemeteryAudit()
        {
            var sb = new StringBuilder();
            var car = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            var focus = FloatingOrigin.ToUtm(car != null ? (float3)car.transform.position : float3.zero);
            var fc = new double2(focus.E, focus.N);
            // The cemeteries of the coarse tiles around the car, each once (a cemetery across a tile edge is in both tiles' features).
            var plots = new List<Cemeteries.Plot>();
            var seen = new HashSet<long>();
            var k0 = TileKey.At(TileKind.Coarse, focus);
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    var k = new TileKey(TileKind.Coarse, k0.I + di, k0.J + dj);
                    var f = world.FeaturesAt(k.Origin + new double2(k.SizeM / 2, k.SizeM / 2));
                    if (f == null) continue;
                    var here = new List<Cemeteries.Plot>();
                    Cemeteries.Near(f.Areas, fc - CemeteryRadius, fc + CemeteryRadius, here);
                    foreach (var p in here) if (seen.Add(p.Id)) plots.Add(p);
                }
            var sw = new TileSceneryWorld(world, null, null);
            var data = new SceneryCellData();
            var scratch = new SceneryBuilder.Scratch();
            var trees = new NativeList<TreeHit>(1024, Allocator.Temp);
            int stones = 0, treesIn = 0, stoneRoad = 0, stonePath = 0, stoneHouse = 0, stoneOut = 0, treeRoad = 0, treePath = 0, treeHouse = 0;
            var bad = new List<string>();
            var paths = new List<Cemeteries.PathSeg>();
            var boxes = new List<FootprintBox>();
            void Obstacles(Cemeteries.Plot p)
            {
                paths.Clear(); boxes.Clear();
                var c = new Utm33((p.Min.x + p.Max.x) / 2, (p.Min.y + p.Max.y) / 2);
                for (int dj = -1; dj <= 1; dj++)
                    for (int di = -1; di <= 1; di++)
                    {
                        var q = new Utm33(c.E + di * 2048, c.N + dj * 2048);
                        Cemeteries.PathSegs(world.PathsAt?.Invoke(q), p.Min - 20, p.Max + 20, paths);
                        var set = world.BuildingsAt(q);
                        if (set != null) foreach (var b in set.Boxes) if (b.Centre.x > p.Min.x - 60 && b.Centre.x < p.Max.x + 60 && b.Centre.y > p.Min.y - 60 && b.Centre.y < p.Max.y + 60) boxes.Add(b);
                    }
            }
            foreach (var p in plots)
            {
                Obstacles(p);
                int ps = 0, pt = 0;
                // Headstones: every scenery cell over the cemetery, built as the layer builds it.
                for (double y = math.floor(p.Min.y / SceneryLayer.CellM) * SceneryLayer.CellM; y < p.Max.y; y += SceneryLayer.CellM)
                    for (double x = math.floor(p.Min.x / SceneryLayer.CellM) * SceneryLayer.CellM; x < p.Max.x; x += SceneryLayer.CellM)
                    {
                        var origin = new Utm33(x, y);
                        if (!sw.Ready(new Utm33(x + SceneryLayer.CellM / 2, y + SceneryLayer.CellM / 2))) continue;
                        SceneryBuilder.Build(sw, origin, SceneryLayer.CellM, data, scratch);
                        foreach (var s in data.Stones)
                        {
                            if (s.Pos.x < p.Min.x - 1 || s.Pos.x > p.Max.x + 1 || s.Pos.y < p.Min.y - 1 || s.Pos.y > p.Max.y + 1) continue;   // another cemetery's
                            if (!Cemeteries.Inside(p, s.Pos)) { bool other = false; foreach (var o in plots) other |= o != p && Cemeteries.Inside(o, s.Pos); if (!other) { stoneOut++; bad.Add($"stone outside {CemLL(s.Pos)}"); } continue; }
                            ps++;
                            if (Cemeteries.RoadEdge(world.Roads, s.Pos, 30) < 0) { stoneRoad++; bad.Add($"stone on road {CemLL(s.Pos)}"); }
                            if (Cemeteries.PathEdge(paths, s.Pos) < 0) { stonePath++; bad.Add($"stone on path {CemLL(s.Pos)}"); }
                            if (Cemeteries.HouseEdge(boxes, s.Pos) < 0) { stoneHouse++; bad.Add($"stone in house {CemLL(s.Pos)}"); }
                        }
                    }
                // Trees standing inside the outline (placed or scattered).
                trees.Clear();
                var mid = new Utm33((p.Min.x + p.Max.x) / 2, (p.Min.y + p.Max.y) / 2);
                world.Trees.Query(FloatingOrigin.ToWorldXZ(mid), (float)(math.length(p.Max - p.Min) / 2 + 2), trees);
                foreach (var t in trees)
                {
                    if (!Cemeteries.Inside(p, t.Position)) continue;
                    pt++;
                    if (Cemeteries.RoadEdge(world.Roads, t.Position, 30) < 0) { treeRoad++; bad.Add($"tree on road {CemLL(t.Position)}"); }
                    if (Cemeteries.PathEdge(paths, t.Position) < 0) { treePath++; bad.Add($"tree on path {CemLL(t.Position)}"); }
                    if (Cemeteries.HouseEdge(boxes, t.Position) < 0) { treeHouse++; bad.Add($"tree in house {CemLL(t.Position)}"); }
                }
                stones += ps; treesIn += pt;
                double area = 0;
                for (int i = 0, j = p.Ring.Count - 1; i < p.Ring.Count; j = i++) area += (p.Ring[j].x - p.Ring[i].x) * (p.Ring[j].y + p.Ring[i].y);
                sb.AppendLine(FormattableString.Invariant($"cemetery {p.Id} at {CemLL((p.Min + p.Max) / 2)}: {math.abs(area) / 2:0} m2, {ps} stones, {pt} trees, {paths.Count} path pieces, {boxes.Count} houses near"));
            }
            trees.Dispose(); sw.Dispose();
            var layer = game.Scenery;
            int held = layer?.StonesHeld ?? 0, drawn = layer?.StonesDrawn ?? 0;
            var head = new StringBuilder();
            head.AppendLine(FormattableString.Invariant($"cemeteries within {CemeteryRadius:0} m of the car: {plots.Count}; stones {stones}, trees {treesIn}"));
            head.AppendLine($"survey: stones on road {stoneRoad}, on path {stonePath}, in house {stoneHouse}, outside {stoneOut}; trees on road {treeRoad}, on path {treePath}, in house {treeHouse}");
            head.AppendLine(FormattableString.Invariant($"layer: stones held {held} ({held * 64 / 1024.0:0} KB of matrices), drawn last frame {drawn} (cap {Cemeteries.MaxDrawn})"));
            File.WriteAllText(Path.Combine(outDir, "cemetery.txt"), head.ToString() + sb + string.Join("\n", bad.GetRange(0, math.min(bad.Count, 200))) + "\n");
            Debug.Log("PreviewShots: cemetery survey\n" + head);
        }
    }
}
