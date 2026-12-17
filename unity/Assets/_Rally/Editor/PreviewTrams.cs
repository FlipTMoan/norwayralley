using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Presentation;
using Rally.Roads;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewTrams [R]</c> (owner 2026-12-17, Solli plass in Oslo: "tram rails in the street should not block the cars"; editor only,
    /// measuring; also in <c>-previewAll</c>): once the overlays are in, every drawn track (RailMesh.Drawn: tram, light rail, railway, narrow
    /// gauge) within R m (default 1500) of the car is walked every 0.5 m; at each sample the points across it (both rails, the middle and
    /// 0.6 m past each rail) that lie on a surface a car drives on (a car road's carriageway, a junction piece, a car park) are tested:
    /// <list type="bullet">
    /// <item><b>closed</b>: a railway or tram bed (gravel, closed to cars) is drawn on top there;</item>
    /// <item><b>learner</b>: TileWorld.CarMayDrive says no (learner mode holds the car at that kerb);</item>
    /// <item><b>raised</b>: the car's ground (TileWorld.HeightAt) lies more than 3 cm above the car road's own surface there because of a way
    /// closed to cars (a busway or pedestrian street nearest, a bed on top), or above every drawn surface there (two car roads lying on each
    /// other at different heights are listed as overlap, not counted: the road surveys own them);</item>
    /// <item><b>collider</b>: on a car road's carriageway, a solid on the car's layers stands in a 0.6 × 0.7 m box 0.15–0.85 m over the road.</item>
    /// </list>
    /// Places are 5 m cells; every count must be 0. Writes DIR/trams.txt (counts, then each place with the road and patch found there).
    /// <c>-previewTramAt LAT,LON</c> adds a character map of ±15 m round that point to the report. <c>-previewTramCross "NAME|LAT,LON,YAW;…"</c>:
    /// after the survey the car is put at each start, driven straight ahead at 25 km/h for 5 s (learner as the query says) and its metres,
    /// lowest speed after the start and learner holds are logged (<c>PreviewShots tramcross:</c>), with a chase frame (tramcross_NAME).
    /// <c>-previewTramsOff</c>: the old rules (beds over junction pieces and car parks, rails on sleepers there: RibbonMesh.RoadWinsOverBeds; busways
    /// with the NVDB width of their street: RoadGraph.BuswayOwnWidth; the nearest way answers on a car road: TileWorld.CarRoadWins), for a before/after in one clone.
    /// </summary>
    public static partial class PreviewShots
    {
        static float tramRadius;
        static string tramAt, tramCrossSpec;
        static readonly Queue<(string name, float2 at, float yaw)> tramCross = new Queue<(string, float2, float)>();
        static (string name, float2 at, double t0, int holds0, float minKmh, bool started) tramRun;

        /// <summary>Tolerances (m): the car's ground over the drawn road, and the solids box's floor over it.</summary>
        const float TramRise = 0.03f, TramBoxFloor = 0.15f;

        static void TramArgs(string[] args)
        {
            tramRadius = allSurvey ? 1500f : RadiusArg(args, "-previewTrams", 1500f);
            tramAt = Arg(args, "-previewTramAt");
            tramCrossSpec = Arg(args, "-previewTramCross");
            if (Array.IndexOf(args, "-previewTramsOff") >= 0) { RibbonMesh.RoadWinsOverBeds = false; RoadGraph.BuswayOwnWidth = false; TileWorld.CarRoadWins = false; }
        }

        /// <summary>The loaded tracks (one per way id).</summary>
        static List<RoadWay> TramRails()
        {
            var ovs = (IDictionary)typeof(GameController).GetField("overlays", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(game);
            var seen = new HashSet<long>(); var list = new List<RoadWay>();
            foreach (DictionaryEntry e in ovs)
            {
                var d = (TileOverlay)e.Value;
                if (d?.Roads?.Rails == null) continue;
                foreach (var w in d.Roads.Rails) if (w.Nodes != null && w.Nodes.Count > 1 && RailMesh.Drawn(w) && seen.Add(w.Id)) list.Add(w);
            }
            return list;
        }

        /// <summary>The road graph's polygons by 8 m cell (built once per survey from its <c>patchesByTile</c>, which every version of its index keeps).</summary>
        static Dictionary<long, List<(JunctionPatch jp, int t)>> tramPatchCells;

        static void TramPatchIndex(RoadGraph g)
        {
            tramPatchCells = new Dictionary<long, List<(JunctionPatch, int)>>();
            var byTile = (IDictionary)typeof(RoadGraph).GetField("patchesByTile", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(g);
            foreach (var list in byTile.Values)
                foreach (JunctionPatch jp in (IEnumerable)list)
                    for (int t = 0; t + 2 < jp.Tri.Length; t += 3)
                    {
                        double2 a = jp.TriP[jp.Tri[t]], b = jp.TriP[jp.Tri[t + 1]], c = jp.TriP[jp.Tri[t + 2]];
                        double2 lo = math.min(a, math.min(b, c)), hi = math.max(a, math.max(b, c));
                        for (int x = (int)math.floor(lo.x / 8); x <= (int)math.floor(hi.x / 8); x++)
                            for (int z = (int)math.floor(lo.y / 8); z <= (int)math.floor(hi.y / 8); z++)
                            {
                                long k = ((long)x << 32) ^ (uint)z;
                                if (!tramPatchCells.TryGetValue(k, out var l)) tramPatchCells[k] = l = new List<(JunctionPatch, int)>();
                                l.Add((jp, t));
                            }
                    }
        }

        /// <summary>The polygons (junction pieces, areas, paths, beds) whose triangles hold <paramref name="p"/>, each with its height there.</summary>
        static List<(JunctionPatch jp, float y)> PatchesAt(RoadGraph g, double2 p)
        {
            var res = new List<(JunctionPatch, float)>();
            if (tramPatchCells == null) TramPatchIndex(g);
            long key = ((long)(int)math.floor(p.x / 8) << 32) ^ (uint)(int)math.floor(p.y / 8);
            if (!tramPatchCells.TryGetValue(key, out var cellList)) return res;
            foreach (var (jp, t) in cellList)
            {
                int c0 = jp.Tri[t], c1 = jp.Tri[t + 1], c2 = jp.Tri[t + 2];
                double2 a = jp.TriP[c0], v0 = jp.TriP[c1] - a, v1 = jp.TriP[c2] - a, v2 = p - a;
                double den = v0.x * v1.y - v1.x * v0.y;
                if (math.abs(den) < 1e-12) continue;
                double w1 = (v2.x * v1.y - v1.x * v2.y) / den, w2 = (v0.x * v2.y - v2.x * v0.y) / den, w0 = 1 - w1 - w2;
                if (w0 < -1e-9 || w1 < -1e-9 || w2 < -1e-9) continue;
                res.Add((jp, (float)(w0 * jp.TriY[c0] + w1 * jp.TriY[c1] + w2 * jp.TriY[c2])));
            }
            return res;
        }

        /// <summary>The drawn surface a car drives on at <paramref name="p"/> (NaN: none): the highest junction piece or car park there, else a car
        /// road's carriageway (its ribbon formula, as TileWorld.HeightAt). <paramref name="what"/> says which.</summary>
        static float TramRoadRef(RoadGraph g, double2 p, out string what, out RoadHit road)
        {
            what = null; float y = float.NaN;
            foreach (var (jp, py) in PatchesAt(g, p))
                if (!jp.NoCars && (float.IsNaN(y) || py > y)) { y = py; what = jp.Area ? "car park" : "junction piece"; }
            bool near = g.NearestCarRoad(new Utm33(p.x, p.y), 30, RoadLayer.Ground, out road);
            // A polygon is a car's surface where a car road comes within 6 m of its carriageway (a junction of pedestrian streets is not).
            if (!float.IsNaN(y)) return near && road.Distance <= road.Half + 6 ? y : float.NaN;
            if (!near || road.Distance > road.Half) return float.NaN;
            float d = (float)road.Distance;
            what = "carriageway";
            return road.RoadY + RoadConstants.RoadLift + RoadConstants.BankHeight(road.Bank, d * road.Side, RoadConstants.FlatHalf(road.Half)) + RoadConstants.SurfaceLift(d, road.Half);
        }

        /// <summary>One point's verdict: null when it is not on a car's surface; else "" (fine) or the failed tests (closed, learner, raised, collider).</summary>
        static string TramProbe(RoadGraph g, double2 p, int solids, out float refY, out float groundY, out string what, out RoadHit road, out string hitName)
            => TramProbe(g, p, solids, out refY, out groundY, out what, out road, out hitName, out _);

        static string TramProbe(RoadGraph g, double2 p, int solids, out float refY, out float groundY, out string what, out RoadHit road, out string hitName, out float drawnY)
        {
            hitName = null; groundY = float.NaN; drawnY = float.NaN;
            refY = TramRoadRef(g, p, out what, out road);
            if (float.IsNaN(refY)) return null;
            var xz = FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
            var sb = new StringBuilder();
            g.PatchAt(new Utm33(p.x, p.y), out bool closed);
            // A bed (gravel, closed to cars) drawn on top of the car's surface; a paved path or square lying on it is the path / square rules'.
            if (closed && g.JunctionSurfaceAt(new Utm33(p.x, p.y), out _, out var topSurface) && topSurface != Surface.Asphalt) sb.Append("closed ");
            world.ReferenceY = refY + 0.5f;   // a car there: decks and tubes answer for its own height
            if (!world.CarMayDrive(xz)) sb.Append("learner ");
            groundY = world.HeightAt(xz); world.ReferenceY = float.NaN;
            // Raised: over the road's own surface and over the top drawn surface there (TyreColliders: the ribbon meshes as probes).
            // Raised: over the car's road surface because of a way closed to cars (a busway, a pedestrian street, a bed: the nearest way or the
            // polygon on top), or over every drawn surface there (TyreColliders: the ribbon meshes as probes). Two car roads lying on each other
            // at different heights are the road surveys' (-previewTyres, -previewProfile), listed here as "overlap" and not counted.
            if (groundY - refY > TramRise)
            {
                drawnY = DrawnRoadY(xz, groundY + 2f, refY - 2f);
                bool byNoCar = closed || g.Nearest(new Utm33(p.x, p.y), 24, RoadLayer.Ground, out var any) && !g.CarWay(any.Id);
                sb.Append(byNoCar || float.IsNaN(drawnY) || groundY - drawnY > TramRise ? "raised " : "overlap ");
            }
            // Solids in the car's path: on a car road's carriageway (a pole at a junction's kerb line, where R610 wants it, is not in the path).
            if (solids != 0 && road.Id != 0 && road.Distance <= road.Half)
            {
                var hits = Physics.OverlapBox(new Vector3(xz.x, refY + TramBoxFloor + 0.35f, xz.y), new Vector3(0.3f, 0.35f, 0.3f), Quaternion.identity, solids, QueryTriggerInteraction.Ignore);
                foreach (var h in hits) { if (h == null || h.GetComponentInParent<Rally.Vehicle.CarController>() != null) continue; hitName = h.gameObject.name; sb.Append("collider "); break; }
            }
            return sb.ToString();
        }

        static readonly string[] TramKinds = { "closed", "learner", "raised", "collider", "overlap" };

        /// <summary>-previewTrams: the survey (see the class summary); DIR/trams.txt.</summary>
        static void TramAudit()
        {
            var g = (RoadGraph)world.Roads;
            var carCtl = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            int solids = carCtl != null ? carCtl.SolidLayers.value : 0;
            var car = FloatingOrigin.ToUtm(((float3)carCtl.transform.position).xz);
            var c2 = new double2(car.E, car.N);
            double R = tramRadius;
            TyreColliders();   // PreviewTyres.cs: probe colliders on the ribbons for the drawn surface
            TramPatchIndex(g);
            var rails = TramRails();
            long samples = 0, onRoad = 0; double metres = 0, roadMetres = 0;
            var places = new Dictionary<(string kind, long, long), (double2 p, string line, int n)>();
            var perKind = new Dictionary<string, int>(); foreach (var k in TramKinds) perKind[k] = 0;
            var lastRefresh = new double2(double.MaxValue);
            foreach (var w in rails)
            {
                float gauge = RailMesh.GaugeOf(w);
                var kind = w.Tag("railway");
                for (int i = 0; i + 1 < w.Nodes.Count; i++)
                {
                    double2 a = new double2(w.Nodes[i].E, w.Nodes[i].N), b = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N);
                    double len = math.distance(a, b); if (len < 1e-3) continue;
                    double2 t = (b - a) / len, n = new double2(-t.y, t.x);
                    for (double s = 0; s < len; s += 0.5)
                    {
                        var c = a + t * s;
                        if (math.distance(c, c2) > R || !world.IsLoaded(FloatingOrigin.ToWorldXZ(new Utm33(c.x, c.y)))) continue;
                        metres += 0.5;
                        if (math.distance(c, lastRefresh) > 20) { lastRefresh = c; world.RefreshColliders(new float3(FloatingOrigin.ToWorldXZ(new Utm33(c.x, c.y)).x, 0, FloatingOrigin.ToWorldXZ(new Utm33(c.x, c.y)).y)); }
                        bool any = false;
                        foreach (var off in new[] { 0.0, -gauge * 0.5, gauge * 0.5, -gauge * 0.5 - 0.6, gauge * 0.5 + 0.6 })
                        {
                            var p = c + n * off;
                            var why = TramProbe(g, p, solids, out float refY, out float gy, out string what, out var road, out string hitName, out float drawn);
                            if (why == null) continue;
                            samples++; any = true;
                            if (why.Length == 0) continue;
                            foreach (var k in why.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                            {
                                var key = (k, (long)math.floor(p.x / 5), (long)math.floor(p.y / 5));
                                if (places.TryGetValue(key, out var old)) { places[key] = (old.p, old.line, old.n + 1); continue; }
                                g.PatchAt(new Utm33(p.x, p.y), out bool closed);
                                string roadTxt = road.Id != 0 ? FormattableString.Invariant($"car road {road.Id} {g.KindOf(road.Id) ?? "?"} at {road.Distance:0.0} of half {road.Half:0.0}") : "no car road";
                                g.Nearest(new Utm33(p.x, p.y), 30, RoadLayer.Ground, out var any0);
                                string nearTxt = any0.Id != 0 && any0.Id != road.Id ? FormattableString.Invariant($", nearest way {any0.Id} {g.KindOf(any0.Id) ?? "?"} at {any0.Distance:0.0} of half {any0.Half:0.0}") : "";
                                if (g.Nearest(new Utm33(p.x, p.y), 12, RoadLayer.Deck, out var dk)) nearTxt += FormattableString.Invariant($", deck {dk.Id} {g.KindOf(dk.Id) ?? "?"} at {dk.Distance:0.0} y {dk.RoadY - refY:+0.0;-0.0}");
                                if (g.Nearest(new Utm33(p.x, p.y), 12, RoadLayer.Tunnel, out var tn)) nearTxt += FormattableString.Invariant($", tube {tn.Id} at {tn.Distance:0.0} y {tn.RoadY - refY:+0.0;-0.0}");
                                places[key] = (p, FormattableString.Invariant($"{k,-8} {LL(p)} track {w.Id} {kind} on {what}: ref {refY:0.000} ground {gy:0.000} (+{gy - refY:0.000}) drawn {drawn:0.000} top patch {(closed ? "closed to cars" : "open")}; {roadTxt}{nearTxt}{(hitName != null ? " solid " + hitName : "")}"), 1);
                            }
                        }
                        if (any) { onRoad++; roadMetres += 0.5; }
                    }
                }
            }
            foreach (var key in places.Keys) perKind[key.kind]++;
            var sb = new StringBuilder(FormattableString.Invariant($"# trams within {R:0} m of {LL(c2)}: {rails.Count} drawn tracks, {metres / 1000:0.00} km walked, {roadMetres:0} m on a car's surface, {samples} points tested (rules on: {RibbonMesh.RoadWinsOverBeds && RoadGraph.BuswayOwnWidth && TileWorld.CarRoadWins})\n"));
            foreach (var k in TramKinds) sb.Append(k == "overlap" ? $"# car roads on each other at another height (not counted, road surveys): {perKind[k]}\n" : $"# count {k}: {perKind[k]}\n");
            var rows = new List<(string kind, double2 p, string line, int n)>();
            foreach (var kv in places) rows.Add((kv.Key.kind, kv.Value.p, kv.Value.line, kv.Value.n));
            rows.Sort((x, y) => y.n.CompareTo(x.n));
            foreach (var r in rows) sb.Append(r.line).Append(FormattableString.Invariant($" points {r.n}\n"));
            if (tramAt != null) sb.Append(TramMap(g, tramAt, solids));
            File.WriteAllText(Path.Combine(outDir, "trams.txt"), sb.ToString());
            Debug.Log($"PreviewShots trams: {rails.Count} tracks, {roadMetres:0} m on a car's surface, closed {perKind["closed"]} learner {perKind["learner"]} raised {perKind["raised"]} collider {perKind["collider"]}");
        }

        /// <summary>-previewTramAt: ±15 m round a point every 0.5 m (north up). ' ' no car surface, '.' fine, '#' track (RailMesh lines),
        /// C closed, L learner, R raised, X collider (first that fails).</summary>
        static string TramMap(RoadGraph g, string at, int solids)
        {
            var v = at.Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var u = Proj.ToUtm(new LatLon(double.Parse(v[0], inv), double.Parse(v[1], inv)));
            var c = new double2(u.E, u.N);
            world.RefreshColliders(new float3(FloatingOrigin.ToWorldXZ(u).x, 0, FloatingOrigin.ToWorldXZ(u).y));
            TyreColliders();
            TramPatchIndex(g);
            var rails = TramRails();
            bool OnTrack(double2 p)
            {
                foreach (var w in rails)
                    for (int i = 0; i + 1 < w.Nodes.Count; i++)
                    {
                        double2 a = new double2(w.Nodes[i].E, w.Nodes[i].N), ab = new double2(w.Nodes[i + 1].E, w.Nodes[i + 1].N) - a;
                        double l2 = math.lengthsq(ab); double t = l2 > 1e-9 ? math.saturate(math.dot(p - a, ab) / l2) : 0;
                        double d = math.distance(p, a + ab * t);
                        if (math.abs(d - RailMesh.GaugeOf(w) * 0.5) < 0.2) return true;
                    }
                return false;
            }
            var sb = new StringBuilder($"\n# map ±15 m round {at} (N up, 0.5 m): ' ' no car surface, '.' fine, '#' on a rail and fine, C closed, L learner, R raised, X collider\n");
            for (int j = 30; j >= -30; j--)
            {
                for (int i = -30; i <= 30; i++)
                {
                    var p = c + new double2(i * 0.5, j * 0.5);
                    var why = TramProbe(g, p, solids, out _, out _, out _, out _, out _);
                    char ch = why == null ? ' ' : why.StartsWith("closed") ? 'C' : why.StartsWith("learner") ? 'L' : why.StartsWith("raised") ? 'R' : why.StartsWith("collider") ? 'X' : OnTrack(p) ? '#' : '.';
                    sb.Append(ch);
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>-previewTramCross: the runs queued (car placed, a straight-ahead driver), engine started; step 60 drives them.</summary>
        static void TramCrossPlan()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var spec in tramCrossSpec.Split(';'))
            {
                var part = spec.Split('|'); if (part.Length != 2) continue;
                var v = part[1].Split(',');
                var xz = FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(double.Parse(v[0], inv), double.Parse(v[1], inv))));
                tramCross.Enqueue((part[0], xz, math.radians(v.Length > 2 ? float.Parse(v[2], inv) : 0f)));
            }
            cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            if (rt == null) rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            if (rig != null) rig.enabled = true;
            var ctl = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            ctl.Driver = new Rally.Vehicle.ScriptedDriver { TargetKmh = 25f, SteerGain = 0f };
            BrowserDom.LocalSet(WelcomeCard.StorageKey, "1");   // the first-drive welcome card would hold the countdown
            game.StartEngine();
            tramRun = default;
        }

        /// <summary>Step 60: wait for the countdown; each run 5 s from its start; a chase frame and a log line; then finish.</summary>
        static double tramWait0, tramWaitLog;

        static void TramCrossTick(double now)
        {
            if (game.Phase != Phase.Racing)
            {
                if (tramWait0 == 0) tramWait0 = now;
                if (now > tramWaitLog) { tramWaitLog = now + 5; Debug.Log($"PreviewShots tramcross: waiting, phase {game.Phase}, timeScale {Time.timeScale}"); }
                if (game.Hud != null && game.Hud.WelcomeVisible) game.Hud.WelcomeVisible = false;
                if (game.Phase == Phase.Intro) game.StartEngine();
                if (now - tramWait0 > 60) { Debug.Log("PreviewShots tramcross: no countdown in 60 s, runs left out"); Finish(0); }
                return;
            }
            var ctl = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            if (tramRun.name != null)
            {
                float kmh = ctl.State.SpeedKmh;
                if (now - tramRun.t0 > 2.0 && kmh < tramRun.minKmh) tramRun.minKmh = kmh;
                if (now - tramRun.t0 < 5.0) return;
                float m = math.distance(ctl.State.Pos.xz, tramRun.at);
                int holds = (ctl.Guide?.Holds ?? 0) - tramRun.holds0;
                Debug.Log(FormattableString.Invariant($"PreviewShots tramcross: {tramRun.name} {m:0.0} m in 5 s, lowest {tramRun.minKmh:0} km/h after 2 s, learner holds {holds}, learner {(ctl.Learner != null ? "on" : "off")}, contacts {ctl.Diagnostics.Contacts} → {(m > 20 && tramRun.minKmh > 10 ? "PASSES" : "STOPPED")}"));
                cam.targetTexture = rt; cam.Render(); Save($"tramcross_{tramRun.name}");
                tramRun = default;
            }
            if (tramCross.Count == 0) { Finish(0); return; }
            var (name, at, yaw) = tramCross.Dequeue();
            ctl.ResetTo(at, yaw);
            tramRun = (name, at, now, ctl.Guide?.Holds ?? 0, float.MaxValue, true);
        }
    }
}
