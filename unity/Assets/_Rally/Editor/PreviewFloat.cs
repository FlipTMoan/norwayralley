using System;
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
    /// <c>-previewFloat</c> (owner report 2026-12-16, "the house next to the road hangs halfway in the air"; editor only, measuring):
    /// every house of every loaded coarse tile, its footprint ring sampled every <see cref="FloatStep"/> m, the drawn ground
    /// (<see cref="TileWorld.CarvedHeightAt"/>) against the foot of its plinth (<see cref="BuildingSet.Plinths"/>). A floating house: the
    /// plinth foot more than <see cref="FloatGap"/> over the drawn ground at some point of its ring (a gap under the wall). Also counts
    /// houses with a ring point on a road's flat band (on the road). Writes DIR/float.txt (counts, worst, every hit). Ring points over a coarse tile without heights are skipped (they read 0).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool floatSurvey;
        const float FloatGap = 0.3f, FloatStep = 1.5f;

        static void FloatAudit()
        {
            var roads = world.Roads;
            int houses = 0, floats = 0, onRoad = 0; float worst = 0; string worstAt = "-";
            var sb = new StringBuilder();
            foreach (var kv in world.Tiles)
            {
                var key = kv.Key; var t = kv.Value;
                if (key.Kind != TileKind.Coarse || !t.HasHeights) continue;
                var set = world.BuildingsAt(key.Origin + new double2(key.SizeM / 2, key.SizeM / 2));
                if (set == null) continue;
                for (int h = 0; h < set.Boxes.Count && h < set.Plinths.Count; h++)
                {
                    float foot = set.Plinths[h];
                    if (float.IsNaN(foot)) continue;
                    var c = set.Boxes[h].Centre; var ring = set.Rings[h];
                    houses++;
                    float gap = float.NegativeInfinity; double2 gapAt = c; bool road = false;
                    for (int i = 0; i < ring.Length; i++)
                    {
                        float2 a = ring[i], b = ring[(i + 1) % ring.Length];
                        int n = math.max(1, (int)math.ceil(math.distance(a, b) / FloatStep));
                        for (int k = 0; k < n; k++)
                        {
                            var q = c + (double2)math.lerp(a, b, k / (float)n); var p = new Utm33(q.x, q.y);
                            if (!world.Tiles.TryGetValue(TileKey.At(TileKind.Coarse, p), out var under) || !under.HasHeights) continue;
                            float drawn = world.CarvedHeightAt(p);
                            if (float.IsNaN(drawn)) continue;
                            if (foot - drawn > gap) { gap = foot - drawn; gapAt = q; }
                            if (!road && roads != null && roads.Nearest(p, 20, RoadLayer.Ground, out var g) && g.Distance < RoadConstants.FlatHalf(g.Half)) road = true;
                        }
                    }
                    if (road) onRoad++;
                    if (gap <= FloatGap) continue;
                    floats++;
                    var ll = Proj.ToLatLon(new Utm33(gapAt.x, gapAt.y));
                    string at = FormattableString.Invariant($"{ll.Lat:0.000000},{ll.Lon:0.000000}");
                    if (gap > worst) { worst = gap; worstAt = at; }
                    // Why the ground is low there: the natural DTM (fine detail under the coarse sample the plinth was set from) or a carve
                    // (drawn under natural), and the nearest road of any layer.
                    var gp = new Utm33(gapAt.x, gapAt.y);
                    float nat = world.BaseHeightAt(gp), drawnAt = world.CarvedHeightAt(gp);
                    string near = roads != null && roads.Nearest(gp, 40, out var rh) ? FormattableString.Invariant($" road {rh.Distance:0.0} m (half {rh.Half:0.0}{(rh.Bridge ? " bridge" : rh.Tunnel ? " tunnel" : "")})") : "";
                    sb.Append(FormattableString.Invariant($"float {at} gap {gap:0.00} m foot {foot:0.0} natural {nat:0.0} drawn {drawnAt:0.0} {set.Styles[h].Kind}{(road ? " on-road" : "")}{near}\n"));
                }
            }
            string head = FormattableString.Invariant($"# float audit: houses {houses}, floating {floats} (plinth foot > {FloatGap} m over the drawn ground), worst {worst:0.00} m at {worstAt}; on a road's flat band {onRoad}\n");
            Debug.Log("PreviewShots float: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "float.txt"), head + sb);
        }
    }
}
