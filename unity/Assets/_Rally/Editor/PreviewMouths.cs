using System;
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
    /// <c>-previewMouths</c> (2026-12-27, Tåsentunnelen: sky and water through the ground beside a portal; owner's rule: no holes in the ground; editor only, measuring): every portal within
    /// PortalWings.Near of the car. How high the ground stands at the sides of the cut in front of it (<c>open</c>: what one looked in under
    /// before), what of that no wing wall covers (<c>left</c>), how much narrower the cut is for a road beside it (<c>beside</c>), and roads the cut still goes under (<c>under</c>, m). DIR/mouths.txt.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool mouthSurvey;

        static void MouthAudit()
        {
            var car = (float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position;
            world.UpdateTunnelHoles(car + new float3(0, 50, 0));
            float Mask(float2 q) => world.CarveMaskAt(FloatingOrigin.ToUtm(q));
            float Ground(float2 q) => world.CarvedHeightAt(FloatingOrigin.ToUtm(q));
            var rows = new StringBuilder("# lat,lon  open  left  beside left/right  under\n"); var pts = new List<(float2 at, float road, float top)>();
            int n = 0, open = 0, left = 0, beside = 0, under = 0; float worst = 0;
            foreach (var m in world.Mouths)
            {
                float o = 0, l = 0, u = 0;
                for (int side = -1; side <= 1; side += 2)
                {
                    PortalWings.Points(m, side, Ground, Mask, pts);
                    for (int i = 0; i + 1 < pts.Count; i++)
                        for (int k = 0; k < 4; k++)
                        {
                            float f = k / 4f; var q = math.lerp(pts[i].at, pts[i + 1].at, f); float road = math.lerp(pts[i].road, pts[i + 1].road, f);
                            float a = float.IsNaN(pts[i].top) ? pts[i].road : pts[i].top, b = float.IsNaN(pts[i + 1].top) ? pts[i + 1].road : pts[i + 1].top;
                            float g = math.max(Clipmap.DrawnHeight(q, 2f, Ground, Mask), Clipmap.DrawnHeight(q, 4f, Ground, Mask)), gap = math.min(g, road + m.Top) - road - PortalWings.CutFrom;
                            o = math.max(o, gap); if (gap > 0) l = math.max(l, math.min(g, road + m.Top) - math.max(math.lerp(a, b, f), road + PortalWings.CutFrom));
                        }
                    for (float t = 0.5f; t <= PortalWings.Out; t += 1f)
                        for (float lat = 0; lat < (side > 0 ? m.Left : m.Right) - 0.1f; lat += 0.5f)
                            if (world.Roads.Nearest(FloatingOrigin.ToUtm(m.At + m.Dir * t + m.Nrm * side * lat), 8, RoadLayer.Ground, out var r) && r.Distance < RoadConstants.FlatHalf(r.Half)
                                && r.RoadY - (m.Y + m.Rise * t) > 0.5f && r.RoadY < m.Y + m.Top) u = math.max(u, r.RoadY - (m.Y + m.Rise * t));
                }
                bool narrow = m.Left < m.Inside - 0.05f || m.Right < m.Inside - 0.05f;
                n++; if (o > 0.05f) open++; if (l > 0.1f) left++; if (narrow) beside++; if (u > 0) under++; worst = math.max(worst, o);
                var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(m.At));
                rows.Append(FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}  {o:0.0}  {l:0.00}  {m.Inside - m.Left:0.0}/{m.Inside - m.Right:0.0}  {u:0.0}\n"));
            }
            string head = FormattableString.Invariant($"MOUTHS {n}: open at the sides without walls {open} (up to {worst:0.0} m), with them {left}; cut narrowed for a road beside it {beside}, still under a road {under}\n");
            File.WriteAllText(Path.Combine(outDir, "mouths.txt"), head + rows);
            Debug.Log("PreviewMouths: " + head);
        }
    }
}
