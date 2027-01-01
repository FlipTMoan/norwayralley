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
        const float FloatGap = 0.3f, FloatStep = 1f, SteepRelief = 3f, SteepSlope = 0.3f, TallFoundation = 3f, SunkWall = 1.5f;
        /// <summary><c>-previewFloatAt LAT,LON</c>: also list every house within 60 m of it.</summary>
        static string floatAt;

        static void FloatAudit()
        {
            var roads = world.Roads;
            int houses = 0, floats = 0, onRoad = 0, dropped = 0, keptOnRoad = 0; float worst = 0; string worstAt = "-";
            // The steep / cliff class (owner 2026-12-16, Lofoten): ground relief round the footprint > SteepRelief m or > SteepSlope of its size.
            int tallDug = 0, dugRoad = 0, dugRail = 0, dugBoth = 0, dugOther = 0; int steep = 0, steepFloats = 0, tall = 0, steepTall = 0, sunk = 0, steepSunk = 0; float tallest = 0; string tallestAt = "-";
            double2 spot = default; bool hasSpot = false;
            if (floatAt != null)
            {
                var v = floatAt.Split(',');
                var u = Proj.ToUtm(new LatLon(double.Parse(v[0], System.Globalization.CultureInfo.InvariantCulture), double.Parse(v[1], System.Globalization.CultureInfo.InvariantCulture)));
                spot = new double2(u.E, u.N); hasSpot = true;
            }
            var sb = new StringBuilder();
            foreach (var kv in world.Tiles)
            {
                var key = kv.Key; var t = kv.Value;
                if (key.Kind != TileKind.Coarse || !t.HasHeights) continue;
                var set = world.BuildingsAt(key.Origin + new double2(key.SizeM / 2, key.SizeM / 2));
                if (set == null) continue;
                dropped += set.OnRoadDropped;
                for (int h = 0; h < set.Boxes.Count && h < set.Plinths.Count; h++)
                {
                    float foot = set.Plinths[h];
                    var c = set.Boxes[h].Centre; var ring = set.Rings[h];
                    // On a road (owner 2026-12-16: none may be): the same test the build applies. Landmarks and stave churches are never
                    // dropped: listed, the road is probably wrong there.
                    bool road = Buildings.OnRoadBand(ring, new Utm33(c.x, c.y), roads);
                    if (float.IsNaN(foot))
                    {
                        if (road && ring.Length > 0) { var kl = Proj.ToLatLon(new Utm33(c.x, c.y)); keptOnRoad++; sb.Append(FormattableString.Invariant($"landmark-on-road {kl.Lat:0.000000},{kl.Lon:0.000000} {set.Styles[h].Kind}\n")); }
                        continue;
                    }
                    houses++;
                    float gap = float.NegativeInfinity; double2 gapAt = c;
                    float loUndug = float.PositiveInfinity; double2 loAt = c; float lo = float.PositiveInfinity, hi = float.NegativeInfinity, floor = h < set.Floors.Count ? set.Floors[h] : float.NaN;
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
                            if (drawn < lo) { lo = drawn; loAt = q; } hi = math.max(hi, drawn); loUndug = math.min(loUndug, world.BaseHeightAt(p));
                        }
                    }
                    if (road) { onRoad++; var ol = Proj.ToLatLon(new Utm33(c.x, c.y)); sb.Append(FormattableString.Invariant($"on-road {ol.Lat:0.000000},{ol.Lon:0.000000} {set.Styles[h].Kind}\n")); }
                    var box = set.Boxes[h];
                    float relief = hi - lo, size = 2 * math.max(box.HalfLength, box.HalfWidth);
                    bool isSteep = relief > SteepRelief || relief > SteepSlope * size;
                    float exposed = floor - lo;                                 // the foundation wall seen on the low side
                    bool isTall = exposed > TallFoundation, isSunk = hi - floor > SunkWall;
                    if (isSteep) steep++;
                    if (isTall) { tall++; if (isSteep) steepTall++; }
                    if (isTall && floor - loUndug <= TallFoundation)   // on the undug ground it would be lower: what digs there, by the reach of the coarse cut (Buildings.RoadBodyReachM, RailBodyReachM)?
                    {
                        tallDug++; var lp = new Utm33(loAt.x, loAt.y);
                        bool byRoad = roads != null && roads.Nearest(lp, 60, RoadLayer.Ground, out var dr) && !dr.Bridge && !dr.Tunnel && dr.Distance < RoadConstants.FlatHalf(dr.Half) + Buildings.RoadBodyReachM && dr.RoadY < world.BaseHeightAt(lp);
                        bool byRail = RailLines.InUse != null && RailLines.InUse.Nearest(loAt, default, Buildings.RailBodyReachM, out int dl, out float ds, out _) && RailLines.InUse.KindAt(dl, ds) == RailLines.Ground && RailLines.InUse.Height(dl, ds) < world.BaseHeightAt(lp);
                        if (byRoad && byRail) dugBoth++; else if (byRoad) dugRoad++; else if (byRail) dugRail++; else dugOther++;
                    }
                    if (isSunk) { sunk++; if (isSteep) steepSunk++; }
                    if (exposed > tallest) { tallest = exposed; var tl = Proj.ToLatLon(new Utm33(c.x, c.y)); tallestAt = FormattableString.Invariant($"{tl.Lat:0.000000},{tl.Lon:0.000000}"); }
                    if (gap > FloatGap && isSteep) steepFloats++;
                    if (hasSpot && math.distance(c, spot) < 60)
                    {
                        var hl = Proj.ToLatLon(new Utm33(c.x, c.y));
                        sb.Append(FormattableString.Invariant($"house {hl.Lat:0.000000},{hl.Lon:0.000000} floor {floor:0.0} foot {foot:0.0} ring ground {lo:0.0}..{hi:0.0} gap {gap:0.00} foundation {exposed:0.0} m size {size:0.0} m {set.Styles[h].Kind}{(isSteep ? " steep" : "")}\n"));
                    }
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
                    sb.Append(FormattableString.Invariant($"float {at} gap {gap:0.00} m foot {foot:0.0} natural {nat:0.0} drawn {drawnAt:0.0} {set.Styles[h].Kind}{(road ? " on-road" : "")}{(isSteep ? FormattableString.Invariant($" steep relief {relief:0.0}") : "")}{near}\n"));
                }
            }
            string head = FormattableString.Invariant($"# float audit: houses {houses}, floating {floats} (plinth foot > {FloatGap} m over the drawn ground), worst {worst:0.00} m at {worstAt}; on a road (carriageway or shoulder, > {Buildings.RoadGrazeM} m) {onRoad}, dropped as on a road {dropped}, landmarks / stave churches on a road (kept) {keptOnRoad}\n")
                + FormattableString.Invariant($"# steep: houses {steep} (ring relief > {SteepRelief} m or > {SteepSlope * 100} % of the size), floating {steepFloats}; foundation wall > {TallFoundation} m: {tall} ({steepTall} steep), tallest {tallest:0.0} m at {tallestAt}; walls sunk > {SunkWall} m: {sunk} ({steepSunk} steep)\n");
            head += FormattableString.Invariant($"# of the foundations > {TallFoundation} m, {tallDug} would be lower than that on the undug ground: a road lower than the ground beside {dugRoad}, a railway {dugRail}, both {dugBoth}, neither {dugOther} (a path, a car park, another house's plot)\n");
            Debug.Log("PreviewShots float: " + head.Trim());
            File.WriteAllText(Path.Combine(outDir, "float.txt"), head + sb);
        }
    }
}
