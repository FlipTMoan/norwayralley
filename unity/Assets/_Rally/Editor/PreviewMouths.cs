using System;
using System.Collections;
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
    /// With a number N: pictures of the N mouths most open before, and of the first with a road beside it, from the driver's place at 250, 100 and 20 m and 60 and 150 m inside (_old: with the holes as before), across the road and from above; and what a frame costs (cost.txt).
    /// </summary>
    public static partial class PreviewShots
    {
        static bool mouthSurvey, mouthRays; static int mouthPictures;
        static readonly HashSet<(int, int)> raysShown = new HashSet<(int, int)>();
        static readonly List<(string, Action)> mouthShots = new List<(string, Action)>();

        /// <summary>Runs before the next picture while it has more to do (PreviewShots, step 2).</summary>
        static IEnumerator mouthHold;

        /// <summary>
        /// What a frame costs at the camera's place with the old holes and the new ones, by turns, in the ordinary frame loop: DIR/cost.txt (ms a frame, 2560 × 1440, the GPU waited for; the editor's own
        /// work is in both).
        /// </summary>
        static IEnumerator MouthCost(string where)
        {
            var target = cam.targetTexture; var big = new RenderTexture(2560, 1440, 24, RenderTextureFormat.ARGB32); var one = new Texture2D(1, 1, TextureFormat.RGBA32, false); cam.targetTexture = big;
            var ms = new List<double>[] { new List<double>(), new List<double>() }; var holes = new int[2];
            for (int round = 0; round < 8; round++)
            {
                int k = round % 2; TileWorld.WholeTubes = k == 1; world.HolesAgain(); int frame = Time.frameCount;
                while (Time.frameCount < frame + 20) yield return null;
                holes[k] = math.min(TileWorld.MaxTunnelHoles, world.TunnelHoleCount); var clock = System.Diagnostics.Stopwatch.StartNew(); frame = Time.frameCount; double last = 0;
                while (Time.frameCount < frame + 60)
                {
                    int f = Time.frameCount; while (Time.frameCount == f) yield return null;
                    var was = RenderTexture.active; RenderTexture.active = big; one.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = was;
                    double t = clock.Elapsed.TotalMilliseconds; ms[k].Add(t - last); last = t;
                }
            }
            cam.targetTexture = target; UnityEngine.Object.DestroyImmediate(big); UnityEngine.Object.DestroyImmediate(one); TileWorld.WholeTubes = true; world.HolesAgain();
            foreach (var l in ms) l.Sort(); double Mid(List<double> l) => l[l.Count / 2];
            File.AppendAllText(Path.Combine(outDir, "cost.txt"), FormattableString.Invariant($"{where}: before {Mid(ms[0]):0.00} ms with {holes[0]} holes, now {Mid(ms[1]):0.00} ms with {holes[1]} (medians of {ms[0].Count} frames; a tenth of them under {ms[0][ms[0].Count / 10]:0.00} and {ms[1][ms[1].Count / 10]:0.00})\n"));
        }

        /// <summary>
        /// The coordinator's rule of 2026-12-27: where ground is cut away, one sees the tube's own shell or its opening behind it, never sky, water or the inside of the hill. From 60 points round each mouth, 15 to
        /// 500 m off and at a car's height, rays to the ground that is cut from there: the ray must meet a tube, a portal, a wing wall or a road before it is in ground that is not cut. As before 2026-12-27
        /// (without walls) and now. rays.txt.
        /// </summary>
        static string MouthRays(List<PortalWings.Mouth> mouths, StringBuilder rows, float3 near)
        {
            var overs = new Dictionary<Collider, (int[] tris, List<Vector2> uv)>();
            const int layer = 31; var made = new List<GameObject>(); GameObject walls = null;
            GameObject Solid(Mesh mesh, Transform like, string name) { var g = new GameObject(name) { layer = layer }; if (like != null) g.transform.SetPositionAndRotation(like.position, like.rotation); g.AddComponent<MeshCollider>().sharedMesh = mesh; made.Add(g); return g; }
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
                if (mf.sharedMesh != null && (mf.name.StartsWith("Tunnels") || mf.name.StartsWith("Ribbon"))) Solid(mf.sharedMesh, mf.transform, mf.name.StartsWith("Tunnels") ? "tube" : "road");
            float Raw(float2 q) => world.CarvedHeightAt(FloatingOrigin.ToUtm(q)); float H(float2 q) => Clipmap.DrawnHeight(q, 2f, Raw, null, dilate: false);
            var seen = new int[2]; var bad = new int[2]; var shell = new int[2]; var details = new StringBuilder();   // (shell: the terrain has no back side, so under its edge one still sees the shell when it is this near)
            const float ShellBehind = 6f; var badMouths = new int[2]; var total = new int[2];
            for (int now = 0; now < 2; now++)
            {
                TileWorld.WholeTubes = now == 1; world.HolesAgain(); world.UpdateTunnelHoles(near); if (walls != null) walls.SetActive(false);
                if (now == 1 && world.Wings.Drawn != null) walls = Solid(UnityEngine.Object.Instantiate(world.Wings.Drawn), null, "wall");
                Physics.SyncTransforms(); var rng = new Unity.Mathematics.Random(11);
                foreach (var m in mouths)
                {
                    int s0 = seen[now], b0 = bad[now]; string first = "";
                    for (int c = 0; c < 60; c++)
                    {
                        float r = 15f * math.pow(33f, rng.NextFloat()), an = rng.NextFloat(math.PI * 2); float2 at = m.At + r * new float2(math.cos(an), math.sin(an)); var eye = new float3(at.x, H(at) + 1.3f, at.y);
                        world.HolesAgain(); world.UpdateTunnelHoles(eye); if (world.CameraInTube || world.GroundCut(eye)) continue;
                        for (int k = 0; k < 12; k++)
                        {
                            float2 q = m.At + m.Dir * rng.NextFloat(-40f, PortalWings.Out) + m.Nrm * rng.NextFloat(-m.Inside - 1f, m.Inside + 1f); var to = new float3(q.x, H(q), q.y); if (!world.GroundCut(to)) continue;
                            float3 d = to - eye; float len = math.length(d); d /= len; bool hidden = false;
                            for (float s = 1f; s < len - 0.3f && !hidden; s += len - s < 15f ? 0.15f : math.min(math.max(0.4f, s * 0.01f), len - s - 14.9f)) { var p = eye + d * s; hidden = p.y < H(p.xz) - 0.05f && !world.GroundCut(p); }
                            if (hidden || Hit(eye, d, len) < len) continue;
                            seen[now]++; float meets = Hit(to, d, 80f); bool hole = false; float into = 0;
                            for (float s = 0.15f; s < math.min(meets, 80f) && !hole; s += 0.15f) { var p = to + d * s; if (InTube(p)) continue; float g = H(p.xz); if (p.y > g + 0.05f) { hole = math.dot(p.xz - m.At, m.Dir) < -1f; into = s; break; } if (p.y < g - 0.05f && !world.GroundCut(p)) { hole = true; into = s; } }
                            if (hole && now == 1) details.Append(FormattableString.Invariant($"{math.dot(q - m.At, m.Dir):0.0} out {math.dot(q - m.At, m.Nrm):0.0} beside of {m.Inside:0.0}, ground {to.y - m.Y:0.0} over the road, from {r:0} m, down {-d.y:0.00}, whole {world.TubesWhole}: under the ground after {into:0.0}, tube or road after {meets:0.0}\n"));
                            if (hole && now == 1 && r < 120f && raysShown.Add((mouths.IndexOf(m), raysShown.Count % 2)) && raysShown.Count <= 12)
                            {
                                float2 e0 = eye.xz, q0 = q; string nm = FormattableString.Invariant($"ray{raysShown.Count}_{r:0}m"); details.Append($"^ picture {nm}\n");
                                mouthShots.Add((nm, () => { TileWorld.WholeTubes = true; world.HolesAgain(); Look(e0, 1.3f, q0, 0f); }));
                                mouthShots.Add((nm + "_near", () => { var f = q0 - e0; float l = math.length(f); Look(q0 - f / l * math.min(l, 8f), 1.3f, q0, 0f); }));
                            }
                            if (hole && meets < ShellBehind) { shell[now]++; }
                            if (hole) { bad[now]++; if (first == "") { var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(at)); first = FormattableString.Invariant($"from {ll.Lat:0.00000},{ll.Lon:0.00000} ({r:0} m) at {math.dot(q - m.At, m.Dir):0.0} m out, {math.dot(q - m.At, m.Nrm):0.0} beside, whole {world.TubesWhole}, {into:0.0} m on"); } }
                        }
                    }
                    if (bad[now] > b0) badMouths[now]++; total[now]++;
                    var at0 = Proj.ToLatLon(FloatingOrigin.ToUtm(m.At)); rows.Append(FormattableString.Invariant($"{(now == 1 ? "now   " : "before")} {at0.Lat:0.00000},{at0.Lon:0.00000}: {bad[now] - b0} of {seen[now] - s0} {first}\n"));
                }
            }
            rows.Append(details); foreach (var g in made) UnityEngine.Object.DestroyImmediate(g); TileWorld.WholeTubes = true; world.HolesAgain();
            return FormattableString.Invariant($"RAYS round {mouths.Count} mouths: into the hill or the sky before {bad[0]} of {seen[0]} ({badMouths[0]} mouths), now {bad[1]} of {seen[1]} ({badMouths[1]} mouths); of these with a tube, wall or road less than {ShellBehind:0} m behind: before {shell[0]}, now {shell[1]}\n");

            // In a tube's room: the hill is over it there, and nothing is cut deep in (until 2026-12-28 every look in through a mouth counted as one into the hill).
            bool InTube(float3 p) => world.Roads.Nearest(FloatingOrigin.ToUtm(p), 16, RoadLayer.Tunnel, out var h) && h.Distance < RoadConstants.TunnelHalf(h.Half, h.Tube) && p.y > h.RoadY - 0.3f && p.y < h.RoadY + RoadConstants.TunnelCrown(h.Half, h.Tube);

            // The ground's height over a tube's face (UV0.x, one value a vertex: RaycastHit.textureCoord asks for two and takes Unity down with it).
            float Over(RaycastHit h)
            {
                if (!overs.TryGetValue(h.collider, out var o)) { var m = ((MeshCollider)h.collider).sharedMesh; var uv = new List<Vector2>(); m.GetUVs(0, uv); overs[h.collider] = o = (m.triangles, uv); }
                var b = h.barycentricCoordinate; int t = h.triangleIndex * 3; return o.uv[o.tris[t]].x * b.x + o.uv[o.tris[t + 1]].x * b.y + o.uv[o.tris[t + 2]].x * b.z;
            }

            // The nearest drawn face ahead; a tube's face over the natural ground is not drawn for who stands outside (Rally/Tunnel _GroundClip; uv.x its ground).
            float Hit(float3 from, float3 dir, float max)
            {
                float gone = 0;
                for (int k = 0; k < 12 && gone < max; k++)
                {
                    if (!Physics.Raycast(from + dir * gone, dir, out var h, max - gone, 1 << layer, QueryTriggerInteraction.Ignore)) return float.PositiveInfinity;
                    if (h.collider.name != "tube" || world.TubesWhole || h.point.y <= Over(h)) return gone + h.distance;
                    gone += h.distance + 0.02f;
                }
                return float.PositiveInfinity;
            }
        }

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
                    PortalWings.Points(m, side, Ground, Mask, pts, world.OnRoad); float run = 0;
                    for (int i = 0; i < pts.Count; i++)
                    {
                        bool wall = !float.IsNaN(pts[i].top); if (!wall) { run = 0; continue; }
                        if (i > 0) { float d = math.distance(pts[i].at, pts[i - 1].at); run += d; all1 += d; } long1 = math.max(long1, run); high1 = math.max(high1, pts[i].top - pts[i].road);
                        var w = FloatingOrigin.ToUtm(pts[i].at + m.Nrm * side * (PortalWings.Thick / 2)); float top = pts[i].top, foot = pts[i].road;
                        world.Roads.Nearest(w, 12, RoadLayer.Ground, out var near); bool on = world.OnRoad(pts[i].at, foot, top) < top || world.OnRoad(pts[i].at + m.Nrm * side * PortalWings.Thick, foot, top) < top;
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
                // Along the road, out (+) or into the tube (−): where a driver is, looking 25 m ahead of him towards or into the tube.
                void Drive(string what, float metres, bool old)
                {
                    float2 Trace(float far)
                    {
                        float2 p = m.At, go = m.Dir * math.sign(far); var layer = far > 0 ? RoadLayer.Ground : RoadLayer.Tunnel;
                        for (float s = 0; s < math.abs(far); s += 5f) { p += go * 5f; if (world.Roads.Nearest(FloatingOrigin.ToUtm(p), 12, layer, out var r)) { p = FloatingOrigin.ToWorldXZ(new Utm33(r.Point.x, r.Point.y)); var t = (float2)r.Tangent; go = math.dot(t, go) < 0 ? -t : t; } }
                        return p;
                    }
                    mouthShots.Add((name + what, () => { TileWorld.WholeTubes = !old; world.HolesAgain(); Look(Trace(metres), 1.3f, metres > 25 || metres < 0 ? Trace(metres - 25) : m.At, 1.6f); }));
                }
                Drive("_250", 250, false); Drive("_100_old", 100, true); Drive("_100", 100, false); Drive("_20_old", 20, true); Drive("_20", 20, false); Drive("_in60_old", -60, true); Drive("_in60", -60, false); Drive("_in150", -150, false);
                mouthShots.Add((name + "_across", () => Look(P(9, -m.Inside + 2), 1.6f, P(6, m.Inside), 1.5f))); mouthShots.Add((name + "_above", () => Look(P(24, -12), 12f, P(4, 1), 0f)));
                if (pic == 1) foreach (var (where, far) in new[] { ("100 m before the mouth", 100f), ("20 m before it", 20f), ("60 m inside", -60f) }) { Drive("_cost" + far.ToString("0"), far, false); mouthShots.Add((name + "_costs" + far.ToString("0"), () => mouthHold = MouthCost(where))); }
            }
            File.WriteAllText(Path.Combine(outDir, "mouths.txt"), head + rows);
            if (mouthRays) { var told = new StringBuilder(); var all = new List<PortalWings.Mouth>(world.Mouths); all.Sort((x, y) => math.distancesq(x.At, car.xz).CompareTo(math.distancesq(y.At, car.xz))); if (all.Count > 8) all.RemoveRange(8, all.Count - 8); string line = MouthRays(all, told, car + new float3(0, 50, 0)); File.WriteAllText(Path.Combine(outDir, "rays.txt"), line + told); Debug.Log("PreviewMouths: " + line); }
        }
    }
}
