using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Rally.Core;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewMouths</c> (2026-12-27, Tåsentunnelen: sky and water through the ground beside a portal's walls; owner's rule: no holes in the ground; editor only, measuring): every
    /// portal within TileWorld.TunnelHoleRadius of the car. How high the terrain stands at the sides of the approach in front of the walls — that height was open where it was cut over the
    /// road (<c>open</c>, before) — what of it still stands over the road now it is lowered (<c>over</c>), and other roads the lowering reaches (<c>road</c>: metres their ground is under
    /// them there). On the 8 m ground alone and as loaded. DIR/mouths.txt.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool mouthSurvey;

        static void MouthAudit()
        {
            var car = (float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position;
            world.UpdateTunnelHoles(car + new float3(0, 50, 0));
            float Mask(float2 q) => world.CarveMaskAt(FloatingOrigin.ToUtm(q));
            float Loaded(float2 q) => world.CarvedHeightAt(FloatingOrigin.ToUtm(q));
            float Coarse(float2 q) { var p = FloatingOrigin.ToUtm(q); return world.Tiles.TryGetValue(TileKey.At(TileKind.Coarse, p), out var t) && t.HasHeights ? t.Grid.Sample(p) : float.NaN; }
            var rows = new StringBuilder("# way lat,lon  8 m ground: open over  as loaded: open over  other road: way, metres its ground is under it\n");
            int n = 0, open = 0, over = 0, openNow = 0, overNow = 0, roads = 0; float worst = 0;
            foreach (var (_, a, b) in world.Mouths)
            {
                float2 at = new float2(a.x, a.y), dir = new float2(a.z, a.w), nrm = new float2(-a.w, a.z);
                if (float.IsNaN(Coarse(at))) continue;
                (float open, float over) Look(Func<float2, float> h)
                {
                    float o = 0, v = 0;
                    foreach (float cell in new[] { 2f, 4f })
                        for (float t = TileWorld.TunnelHoleOverlap; t <= TileWorld.PortalHoleOut; t += 0.5f)
                        {
                            float road = b.x + b.y * t;
                            for (int side = -1; side <= 1; side += 2) o = math.max(o, Clipmap.DrawnHeight(at + dir * t + nrm * side * b.z, cell, h, Mask) - road);
                            for (float lat = -b.z; lat <= b.z; lat += 0.5f) v = math.max(v, Clipmap.DrawnHeight(at + dir * t + nrm * lat, cell, p => Clipmap.MouthSink(p, cell, h(p), world.Mouths), Mask) - road);
                        }
                    return (math.min(o, b.w), v);
                }
                var c = Look(Coarse); var l = Look(Loaded);
                world.Roads.Nearest(FloatingOrigin.ToUtm(at + dir * 5), 6, RoadLayer.Ground, out var own);
                long other = 0; float under = 0;
                for (float t = 0; t <= 10; t += 1)
                    for (int side = -1; side <= 1; side += 2)
                        for (float lat = b.z; lat <= b.z + 2.8f; lat += 0.7f)
                        {
                            var q = at + dir * t + nrm * side * lat;
                            if (!world.Roads.Nearest(FloatingOrigin.ToUtm(q), 8, RoadLayer.Ground, out var r) || r.Id == own.Id || r.Distance > RoadConstants.FlatHalf(r.Half)) continue;
                            float d = r.RoadY + RoadConstants.RoadLift + RoadConstants.CarveLift - (b.x + b.y * t);
                            if (d > 0.3f && d > under && d < b.w) { under = d; other = r.Id; }
                        }
                n++; if (c.open > 0.25f) open++; if (c.over > 0.25f) over++; if (l.open > 0.25f) openNow++; if (l.over > 0.25f) overNow++; if (other != 0) roads++;
                worst = math.max(worst, c.open);
                var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(at));
                rows.Append(FormattableString.Invariant($"{own.Id} {ll.Lat:0.00000},{ll.Lon:0.00000}  {c.open:0.0} {c.over:0.00}  {l.open:0.0} {l.over:0.00}  {(other == 0 ? "-" : $"{other} {under.ToString("0.0", CultureInfo.InvariantCulture)}")}\n"));
            }
            string head = FormattableString.Invariant($"MOUTHS {n}: 8 m ground: cut open at the sides before {open} (up to {worst:0.0} m), terrain over the road now {over}; as loaded: {openNow}, {overNow}; {roads} beside another road\n");
            File.WriteAllText(Path.Combine(outDir, "mouths.txt"), head + rows);
            Debug.Log("PreviewMouths: " + head);
        }
    }
}
