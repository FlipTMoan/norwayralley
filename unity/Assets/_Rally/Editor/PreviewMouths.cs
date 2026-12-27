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
    /// before), what of that no wing wall covers (<c>left</c>), how much narrower the cut is for a road beside it (<c>beside</c>), and roads the cut still goes under (<c>under</c>, m); the walls: metres, the longest and the highest, and points of them on a road or a path (<c>touch</c>). DIR/mouths.txt.
    /// With a number N: pictures of the N mouths most open before, and of the first with a road beside it, from the driver's place at 40 and 14 m, across the road and from above.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool mouthSurvey; static int mouthPictures;
        static readonly List<(string, Action)> mouthShots = new List<(string, Action)>();

        static void MouthAudit()
        {
            var car = (float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position;
            world.UpdateTunnelHoles(car + new float3(0, 50, 0));
            float Mask(float2 q) => world.CarveMaskAt(FloatingOrigin.ToUtm(q));
            float Ground(float2 q) => world.CarvedHeightAt(FloatingOrigin.ToUtm(q));
            var rows = new StringBuilder("# lat,lon  open  left  beside left/right  under  walls m, longest, highest, touch\n"); var pts = new List<(float2 at, float road, float top)>();
            int n = 0, open = 0, left = 0, beside = 0, under = 0, walls = 0, touching = 0; float worst = 0, longest = 0, highest = 0, metres = 0; var pictures = new List<(float open, bool beside, PortalWings.Mouth m, int side)>();
            foreach (var m in world.Mouths)
            {
                float o = 0, l = 0, u = 0, long1 = 0, high1 = 0, all1 = 0; int touch = 0, openSide = 1; string who = "";
                for (int side = -1; side <= 1; side += 2)
                {
                    PortalWings.Points(m, side, Ground, Mask, pts); float run = 0;
                    for (int i = 0; i < pts.Count; i++)
                    {
                        bool wall = !float.IsNaN(pts[i].top); if (!wall) { run = 0; continue; }
                        if (i > 0) { float d = math.distance(pts[i].at, pts[i - 1].at); run += d; all1 += d; } long1 = math.max(long1, run); high1 = math.max(high1, pts[i].top - pts[i].road);
                        // On a road: in its carriageway or on its shoulder, at its level or standing up through it. On a path or a square: in its drawn surface.
                        var w = FloatingOrigin.ToUtm(pts[i].at + m.Nrm * side * (PortalWings.Thick / 2)); float top = pts[i].top, foot = pts[i].road;
                        bool on = world.Roads.Nearest(w, 12, RoadLayer.Ground, out var near) && near.Distance < RoadConstants.FlatHalf(near.Half) - 0.1f && near.RoadY < top - 0.3f && near.RoadY > foot - 2f;
                        on |= world.Roads is IJunctionSurfaces js && js.JunctionSurfaceAt(w, out float jy, out _) && jy < top - 0.3f && jy > foot - 2f;
                        if (on) { touch++; if (touch == 1) who = FormattableString.Invariant($"{near.Id} {near.Distance:0.0} of {RoadConstants.FlatHalf(near.Half):0.0} m, {near.RoadY - foot:0.0} up"); }
                    }
                    for (int i = 0; i + 1 < pts.Count; i++)
                        for (int k = 0; k < 4; k++)
                        {
                            float f = k / 4f; var q = math.lerp(pts[i].at, pts[i + 1].at, f); float road = math.lerp(pts[i].road, pts[i + 1].road, f);
                            float a = float.IsNaN(pts[i].top) ? pts[i].road : pts[i].top, b = float.IsNaN(pts[i + 1].top) ? pts[i + 1].road : pts[i + 1].top;
                            float g = math.max(Clipmap.DrawnHeight(q, 2f, Ground, Mask), Clipmap.DrawnHeight(q, 4f, Ground, Mask)), gap = math.min(g, road + m.Top) - road - m.Cut;
                            if (gap > o) { o = gap; openSide = side; } if (gap > 0) l = math.max(l, math.min(g, road + m.Top) - math.max(math.lerp(a, b, f), road + m.Cut));
                        }
                    for (float t = 0.5f; t <= PortalWings.Out; t += 1f)
                        for (float lat = 0; lat < (side > 0 ? m.Left : m.Right) - 0.1f; lat += 0.5f)
                            if (world.Roads.Nearest(FloatingOrigin.ToUtm(m.At + m.Dir * t + m.Nrm * side * lat), 8, RoadLayer.Ground, out var r) && r.Distance < RoadConstants.FlatHalf(r.Half)
                                && r.RoadY - (m.Y + m.Rise * t) > 0.5f && r.RoadY < m.Y + m.Top) u = math.max(u, r.RoadY - (m.Y + m.Rise * t));
                }
                bool narrow = m.Left < m.Inside - 0.05f || m.Right < m.Inside - 0.05f;
                n++; if (o > 0.05f) open++; if (l > 0.1f) left++; if (narrow) beside++; if (u > 0) under++; worst = math.max(worst, o); if (long1 > 0 || high1 > 0) walls++; if (touch > 0) touching++; longest = math.max(longest, long1); highest = math.max(highest, high1); metres += all1;
                pictures.Add((o, narrow, m, openSide));
                var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(m.At));
                rows.Append(FormattableString.Invariant($"{ll.Lat:0.00000},{ll.Lon:0.00000}  {o:0.0}  {l:0.00}  {m.Inside - m.Left:0.0}/{m.Inside - m.Right:0.0}  {u:0.0}  {all1:0} {long1:0.0} {high1:0.0} {touch} {who}\n"));
            }
            string head = FormattableString.Invariant($"MOUTHS {n}: open at the sides without walls {open} (up to {worst:0.0} m), with them {left}; cut narrowed for a road beside it {beside}, still under a road {under}; mouths with walls {walls}, {metres:0} m of them, the longest {longest:0.0} m, the highest {highest:0.0} m; mouths with a wall on a road or a path {touching}\n");
            File.WriteAllText(Path.Combine(outDir, "mouths.txt"), head + rows);
            Debug.Log("PreviewMouths: " + head);
            pictures.Sort((x, y) => y.open.CompareTo(x.open)); int pic = 0; bool one = false;
            foreach (var (o, narrow, m, side) in pictures)
            {
                if (pic >= mouthPictures && (one || !narrow) || mouthPictures == 0) { if (one || mouthPictures == 0) break; continue; }
                one |= narrow; pic++; var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(m.At)); string name = FormattableString.Invariant($"mouth{pic}_{o:0.0}m{(narrow ? "_road" : "")}");
                rows.Append(FormattableString.Invariant($"# {name} {ll.Lat:0.00000},{ll.Lon:0.00000}\n"));
                float2 P(float t, float lat) => m.At + m.Dir * t + m.Nrm * side * lat;
                mouthShots.Add((name + "_40", () => Look(P(40, 0), 1.3f, P(0, 0), 2f))); mouthShots.Add((name + "_14", () => Look(P(14, 0), 1.3f, P(2, 2), 2f)));
                mouthShots.Add((name + "_across", () => Look(P(9, -m.Inside + 2), 1.6f, P(6, m.Inside), 1.5f))); mouthShots.Add((name + "_above", () => Look(P(24, -12), 12f, P(4, 1), 0f)));
            }
            File.WriteAllText(Path.Combine(outDir, "mouths.txt"), head + rows);
        }
    }
}
