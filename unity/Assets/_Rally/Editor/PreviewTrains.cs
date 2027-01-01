using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Rally.Core;
using Rally.Geo;
using Rally.Presentation;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTrains "NAME|LAT,LON|LINE|FRONT|ALONG,SIDE,UP|ALONG,UP[|WAITS];…"</c> (with PreviewShots.Run -previewLive, <c>&amp;trains=on</c> in the query): the next train
    /// of a line (<c>*</c>: any; <c>F6!</c>: the one of that line that runs the other way) past the track nearest to a place, held where its front is FRONT m past it; the camera
    /// ALONG m further the train's way, SIDE m to its right, UP m over the rails, looking at a point ALONG m on and UP over the rails. WAITS of 0.6 s for the ground (20).
    /// <c>-previewTrainSurvey</c>: within 2 km of the start, every 10 m of the trains' tracks: the height a train stands at against the drawn track and the ground, and houses in the way.
    /// </summary>
    public static partial class PreviewShots
    {
        static void TrainShots(CameraRig rig)
        {
            var args = Environment.GetCommandLineArgs(); string spec = Arg(args, "-previewTrains"); var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (spec != null)
                foreach (var one in spec.Split(';'))
                {
                    var f = one.Split('|'); if (f.Length < 6 || game.Trains == null) { Debug.Log($"PreviewShots: trains: {one}: {(game.Trains == null ? "no trains" : "not understood")}"); continue; }
                    double[] V(string s) => Array.ConvertAll(s.Split(','), x => double.Parse(x, inv));
                    var ll = V(f[1]); var cam3 = V(f[4]); var look = V(f[5]); double front = double.Parse(f[3], inv); var clock = game.Trains.Clock; var u = Proj.ToUtm(new LatLon(ll[0], ll[1]));
                    bool back = f[2].EndsWith("!"); string line = f[2].TrimEnd('!'); if (line == "*") line = null;
                    DateTime when = default; string what = null; bool found = false;
                    // the line may use the next track: a few metres to each side are tried
                    for (int k = 0; k <= 40 && !found; k++) for (int q = 0; q < 2 && !found; q++) { int o = (k * 3) * (q == 0 ? 1 : -1); found = clock.NextPast(new double2(u.E + o, u.N + o * 0.3), 600, game.TrainTime(), out when, out what, line, back) || clock.NextPast(new double2(u.E, u.N + o), 600, game.TrainTime(), out when, out what, line, back); }
                    if (!found) { Debug.Log($"PreviewShots: trains: {f[0]}: no {f[2]} within 600 m"); continue; }
                    // the train whose middle is at the place at that moment; held where its front is
                    var near = new List<TrainNow>(); clock.Near(when, new double2(u.E, u.N), 900, near); if (near.Count == 0) continue;
                    TrainNow n = default; foreach (var x in near) if (n.Run == null || what.StartsWith(clock.Table.Lines[x.Run.Pattern.Line].Code + " ") && (n.Distance > x.Distance || !what.StartsWith(clock.Table.Lines[n.Run.Pattern.Line].Code + " "))) n = x;
                    double at = n.Pose.S, want = at + front - n.Run.Consist.Length * 0.5, lo = -30, hi = 30; var leg = n.Run.Pattern.Legs[n.Pose.Leg];
                    for (int k = 0; k < 40; k++) { double m = (lo + hi) * 0.5; var q = n.Run.Pose(n.T + m); if (q.Leg > n.Pose.Leg || q.Leg == n.Pose.Leg && q.S > want) hi = m; else lo = m; }
                    var held = when.AddMinutes(lo); string name = "30_" + f[0]; Debug.Log(FormattableString.Invariant($"PreviewShots: trains: {f[0]}: {what}, held at {held:ddd HH:mm:ss}"));
                    void Pose()
                    {
                        if (rig != null) rig.enabled = false;
                        game.TrainsHeld = held;
                        var p = game.Trains.Track(leg, at + cam3[0], out float y, out var d, out _); var r = new double2(d.y, -d.x); p += r * cam3[1]; var q = game.Trains.Track(leg, at + look[0], out float yq, out _, out _);
                        var from = FloatingOrigin.ToWorld(new Utm33(p.x, p.y), y + (float)cam3[2]); float g = world.IsLoaded(from.xz) ? world.HeightAt(from.xz) : float.NaN; if (from.y < g + 0.8f) from.y = g + 0.8f;
                        var to = FloatingOrigin.ToWorld(new Utm33(q.x, q.y), yq + (float)look[1]); cam.transform.SetPositionAndRotation(from, Quaternion.LookRotation((Vector3)(to - from), Vector3.up));
                    }
                    int waits = f.Length > 6 ? int.Parse(f[6]) : 20; for (int i = 0; i < waits; i++) shots.Enqueue((name, Pose));
                    shots.Enqueue((name, () => { Pose(); Debug.Log("PreviewShots: trains: " + f[0] + ": " + TrainLine()); }));
                }
            if (Array.IndexOf(args, "-previewTrainSurvey") >= 0) shots.Enqueue(("31_survey", TrainSurvey));
        }

        static string TrainLine() { var t = game.Trains; var sb = new StringBuilder(); foreach (var n in t.Now) sb.Append(FormattableString.Invariant($"{n.Run.Consist.Name} {t.Clock.Describe(n).Replace('\n', ' ')} {n.Distance:0} m away; ")); return sb.ToString(); }

        static void TrainSurvey()
        {
            var t = game.Trains;
            if (t == null) { Debug.LogError("PreviewShots: trains: NO SURVEY, the trains are off: the link needs &trains=on"); File.WriteAllText(Path.Combine(outDir, "trains.txt"), "NO SURVEY: the link needs &trains=on\n"); return; }
            var rail = t.Clock.Rail; int n = 0, off = 0, buried = 0, high = 0, undrawn = 0; float worst = 0; int trees = 0; int[] over = new int[4], overRail = new int[4]; var overWorst = new float[4]; var hits = new Unity.Collections.NativeList<TreeHit>(16, Unity.Collections.Allocator.Persistent); var sb = new StringBuilder(); var legs = new HashSet<int>();
            foreach (var p in t.Clock.Table.Patterns)
                foreach (var leg in p.Legs)
                    for (int i = 0; i < leg.State.Length; i++)
                    {
                        int link = leg.State[i] >> 1; if (!legs.Add(link)) continue;
                        for (float s = 5; s < rail.Links[link].Length; s += 10)
                        {
                            var c = rail.At(link, s, out _); var w0 = FloatingOrigin.ToWorldXZ(new Utm33(c.x, c.y)); if (math.length(w0) > 2000f || !world.IsLoaded(w0) || t.RailsAt(c) == null) continue;   // (the start is the scene's origin; far tiles may still be on their way)
                            byte kind = rail.KindAt(link, s); if (kind == RailLines.Tunnel) continue;
                            float along = (leg.State[i] & 1) != 0 ? leg.At[i] + s : leg.At[i + 1] - s; var at = t.Track(leg, along, out float y, out _, out _); var xz = FloatingOrigin.ToWorldXZ(new Utm33(at.x, at.y));
                            float drawn = kind == RailLines.Bridge ? rail.Height(link, s) + RailTracks.Top : RailMesh.SurfaceY(t.Roads, at), ground = world.CarvedHeightAt(new Utm33(at.x, at.y)); n++;
                            var ll = Proj.ToLatLon(new Utm33(at.x, at.y)); void Say(string what, float by) { if (sb.Length < 60000) sb.AppendLine(FormattableString.Invariant($"{what} {by:0.00} m at {ll.Lat:0.00000},{ll.Lon:0.00000} link {link} {(kind == RailLines.Bridge ? "bridge" : "ground")}")); }
                            hits.Clear(); world.Trees.Query(xz, 2.2f, hits); trees += hits.Length; if (hits.Length > 0) Say("tree on the bed", math.distance(FloatingOrigin.ToWorldXZ(new Utm33(hits[0].Position.x, hits[0].Position.y)), xz));
                            if (float.IsNaN(drawn)) { undrawn++; Say("no track drawn", 0); continue; }
                            if (kind == RailLines.Ground)   // across the bed (its middle, the rails, its edges), as the landscape's rings draw the ground: 2 m triangles near by, 4, 8 and 16 m further off
                                for (int ring = 0; ring < 4; ring++)
                                {
                                    float most = float.NegativeInfinity, mostRail = float.NegativeInfinity; rail.At(link, s, out var dir); var side = math.normalizesafe(new float2(-(float)dir.y, (float)dir.x));
                                    foreach (float u in new[] { 0f, -0.75f, 0.75f, -1.6f, 1.6f })
                                    {
                                        float g = Clipmap.DrawnHeight(xz + side * u, 2f * (1 << ring), q => world.CarvedHeightAt(FloatingOrigin.ToUtm(q)), q => world.CarveMaskAt(FloatingOrigin.ToUtm(q))) - drawn;
                                        most = math.max(most, g); if (math.abs(u) < 1f) mostRail = math.max(mostRail, g - RailMesh.RailTop);
                                    }
                                    overWorst[ring] = math.max(overWorst[ring], most); if (mostRail > 0f) overRail[ring]++;
                                    if (most > 0.02f) { over[ring]++; if (ring == 0) Say("ground through the bed", most); }
                                }
                            float d = y - RailMesh.RailTop - drawn; worst = math.max(worst, math.abs(d)); if (math.abs(d) > 0.5f) { off++; Say("train off the drawn track", d); }
                            if (ground > y + 0.3f) { buried++; Say("ground over the rails", ground - y); } else if (kind == RailLines.Ground && ground < y - 1.5f) { high++; Say("ground under the bed", y - ground); }
                        }
                    }
            string head = FormattableString.Invariant($"trains' tracks in the loaded tiles: {n} places 10 m apart; train more than 0.5 m off the drawn track {off} (worst {worst:0.00}), no track drawn {undrawn}, ground over the rails {buried}, ground 1.5 m and more under the bed {high}, trees within 2.2 m {trees}"); hits.Dispose();
            for (int ring = 0; ring < 4; ring++) head += FormattableString.Invariant($"\n{2 << ring} m triangles: ground through the bed (over 2 cm, middle, rails or edges) at {over[ring]} places, over a rail {overRail[ring]}, most {overWorst[ring]:0.00} m");
            Debug.Log("PreviewShots: trains: " + head); File.WriteAllText(Path.Combine(outDir, "trains.txt"), head + "\n" + sb);
            sb.Clear(); foreach (var c in game.Crossings.All) { var ll = Proj.ToLatLon(new Utm33(c.At.x, c.At.y)); sb.AppendLine(FormattableString.Invariant($"crossing {c.Site} kind {c.Kind} at {ll.Lat:0.00000},{ll.Lon:0.00000} half {c.Half:0.0} arm {c.Arm:0.0} {(c.Plant.Use == LevelCrossings.Use ? "ours" : "NVDB's lamps")}")); }
            File.WriteAllText(Path.Combine(outDir, "crossings.txt"), sb.ToString());
        }
    }
}
