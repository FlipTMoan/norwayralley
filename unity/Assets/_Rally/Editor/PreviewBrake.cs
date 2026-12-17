using System;
using System.Collections.Generic;
using System.IO;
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
    /// <c>-previewBrake [R]</c> (owner 2026-12-17, Knarrlagsundet bru: "on the bridge the car only goes forward even if I press the
    /// brake button"; editor only, measuring): every bridge deck of a car road within R m (default 3000) of the car, at least 25 m
    /// long, is driven in both directions the way a player does it: the car is put on the deck 30 % in from its end (as the game
    /// places it), sent off at 50 km/h, the touch THROTTLE held 0.3 s, then the touch BRAKE held (TouchInput, the button's own path)
    /// until it stands, and 2 s more (the brake button then reverses). Logged per run: metres to stop, the share of braking frames the
    /// car was airborne, the car's height over the ground the game reports (TileWorld.HeightAt) and the metres reversed. A run FAILS when
    /// the car needs more than <see cref="BrakeFailM"/> m to stop or does not reverse. <c>-previewBrakeAt "NAME|LAT,LON,YAW;…"</c> adds runs
    /// from those spots (yaw in degrees from north). Writes DIR/brake.txt (counts, then one line per run) and a chase frame of each failing
    /// run (brake_NAME). Each run also logs the winter road and tyres the car had and the winter maintenance class the game gave it there
    /// (GameController.WinterClassAt) against its own road's (WinterRoads.ClassFor): winter_class_mismatch must be 0.
    /// <c>-previewBrakeOff</c>: the old class lookup (the ground layer alone: GameController.LayeredWinterClass), for a before/after in one clone.
    /// </summary>
    public static partial class PreviewShots
    {
        static float brakeRadius;
        static string brakeSpec;
        /// <summary>From 50 km/h at full brake (21 m/s² on asphalt) the car stands after ~5 m; this leaves room for a wet or snowy deck.</summary>
        const float BrakeFailM = 15f;
        static readonly Queue<(string name, float2 at, float yaw)> brakeRuns = new Queue<(string, float2, float)>();
        static readonly StringBuilder brakeLog = new StringBuilder();
        static int brakeFails, brakeCount, brakeStage, brakeClassMismatch, brakeSkipped;
        static double brakeT0, brakeStopAt;
        static string brakeName, brakeClass; static float2 brakeFrom, brakeStartXZ; static float brakeStartKmh;
        static int brakeFrames, brakeAir; static float brakeLiftMax, brakeLiftMin, brakeStopM;
        static bool brakeOverlaysIn;

        static void BrakeArgs(string[] args)
        {
            brakeRadius = RadiusArg(args, "-previewBrake", 3000f);
            brakeSpec = Arg(args, "-previewBrakeAt");
            if (Array.IndexOf(args, "-previewBrakeOff") >= 0) GameController.LayeredWinterClass = false;   // the old rule, for a before/after in one clone
        }

        static bool BrakeOn => brakeRadius > 0 || brakeSpec != null;

        static void BrakePlan()
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (brakeSpec != null)
                foreach (var spec in brakeSpec.Split(';'))
                {
                    var part = spec.Split('|'); if (part.Length != 2) continue;
                    var v = part[1].Split(',');
                    var xz = FloatingOrigin.ToWorldXZ(Proj.ToUtm(new LatLon(double.Parse(v[0], inv), double.Parse(v[1], inv))));
                    brakeRuns.Enqueue((part[0], xz, math.radians(v.Length > 2 ? float.Parse(v[2], inv) : 0f)));
                }
            if (brakeRadius > 0)
            {
                var car = FloatingOrigin.ToUtm(((float3)UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>().transform.position).xz);
                double R = brakeRadius;
                var seen = new HashSet<(long, int)>();
                foreach (var rk in RegionKey.Touching(car.E - R, car.N - R, car.E + R, car.N + R))
                {
                    var net = ((RoadGraph)world.Roads).NetworkOf(rk);
                    if (net == null) continue;
                    foreach (var pc in net.Pieces)
                    {
                        if (pc.Bridge == null || pc.Tunnel != TunnelKind.None || !CarHighway(pc.Raw?.Kind)) continue;
                        for (int i = 0; i < pc.Points.Count; i++)
                        {
                            if (!pc.Bridge[i]) continue;
                            int j = i; while (j + 1 < pc.Points.Count && pc.Bridge[j + 1]) j++;
                            double len = 0; for (int k = i; k < j; k++) len += math.distance(pc.Points[k], pc.Points[k + 1]);
                            var mid = pc.Points[(i + j) / 2];
                            if (len >= 25 && math.distance(mid, new double2(car.E, car.N)) <= R && seen.Add((pc.Way, i)))
                            {
                                string nm = FormattableString.Invariant($"w{pc.Way}_{i}");
                                brakeRuns.Enqueue((nm + "_fwd", At(pc.Points, i, j, len * 0.3, out float yf), yf));
                                brakeRuns.Enqueue((nm + "_back", At(pc.Points, j, i, len * 0.3, out float yb), yb));
                            }
                            i = j;
                        }
                    }
                }
            }
            brakeLog.Append("name start_lat,lon yaw start_kmh stop_m air_share lift_min lift_max reversed_m result winter_road tyres winter_class(game/own road)\n");
            cam = game.MainCamera != null ? game.MainCamera : Camera.main;
            if (rt == null) rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var rig = UnityEngine.Object.FindAnyObjectByType<CameraRig>();
            if (rig != null) rig.enabled = true;
            var ctl = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            ctl.Driver = null;   // the touch buttons drive (CarController.ReadInput), as on a phone
            BrowserDom.LocalSet(WelcomeCard.StorageKey, "1");
            game.StartEngine();
            Debug.Log($"PreviewShots brake: {brakeRuns.Count} runs");
        }

        /// <summary>-previewBrakeAt runs: one line per editor tick while braking (what the car does and what it is asked).</summary>
        static void BrakeTrace(Rally.Vehicle.CarController ctl, float lift)
        {
            ref var s = ref ctl.State; var u = FloatingOrigin.ToUtm(s.Pos.xz); var inp = ctl.LastInput;
            Debug.Log(FormattableString.Invariant($"PreviewShots braketrace: {brakeName} {s.SpeedKmh:0.0} km/h vF {s.VF:0.00} gear {s.Gear} E {u.E:0.0} N {u.N:0.0} y {s.Pos.y:0.00} lift {lift:0.00} grounded {s.Grounded} {s.SurfaceKind} onRoad {s.OnRoad} water {s.WaterDepth:0.00} in T{inp.Throttle:0.0} B{inp.Brake:0.0} S{inp.Steer:0.00} {ctl.Winter} {ctl.Tyres} learner holds {ctl.Guide?.Holds ?? 0} contacts {ctl.Diagnostics.Contacts} mayDrive {world.CarMayDrive(s.Pos.xz)}"));
        }

        /// <summary>The winter maintenance class the game gives the car here (GameController.WinterClassAt) against the class of the run's own
        /// road (WinterRoads.ClassFor of its kind, its drawn surface): "DkC/DkA MISMATCH" when they differ.</summary>
        static string WinterClassCheck(float3 pos)
        {
            var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(pos.xz));
            var m = typeof(GameController).GetMethod("WinterClassAt", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            var game_ = (WinterClass)m.Invoke(game, new object[] { pos, ll.Lat });
            if (!OnADeck(pos, out var deck)) return game_.ToString();
            string kind = ((RoadGraph)world.Roads).KindOf(deck.Id);
            if (kind == null) return game_ + "/unknown";
            var own = WinterRoads.ClassFor(kind, deck.Surface == Surface.Asphalt, ll.Lat, pos.y);
            return own == game_ ? game_.ToString() : $"{game_}/{own}_MISMATCH";
        }

        /// <summary>The deck the car is on: within its carriageway and shoulder, its top within 1.5 m of the car.</summary>
        static bool OnADeck(float3 pos, out RoadHit deck)
            => world.Roads.Nearest(FloatingOrigin.ToUtm(pos.xz), 16, RoadLayer.Deck, out deck) && deck.Distance <= RoadConstants.FlatHalf(deck.Half)
               && math.abs(pos.y - RoadConstants.DeckTop(deck.RoadY)) < 1.5f;

        static bool CarHighway(string k) => k != null && k != "footway" && k != "cycleway" && k != "path" && k != "pedestrian" && k != "steps"
            && k != "bridleway" && k != "busway" && k != "construction" && k != "platform" && k != "corridor" && k != "proposed";

        /// <summary>The point <paramref name="along"/> m from sample <paramref name="from"/> toward <paramref name="to"/> (world XZ) and the heading there.</summary>
        static float2 At(List<double2> pts, int from, int to, double along, out float yaw)
        {
            int step = to > from ? 1 : -1; double left = along;
            for (int k = from; k != to; k += step)
            {
                var a = pts[k]; var b = pts[k + step]; double l = math.distance(a, b);
                if (left <= l || k + step == to)
                {
                    var p = a + (b - a) * math.saturate(left / math.max(l, 1e-6));
                    yaw = (float)math.atan2(b.x - a.x, b.y - a.y);
                    return FloatingOrigin.ToWorldXZ(new Utm33(p.x, p.y));
                }
                left -= l;
            }
            yaw = 0; return FloatingOrigin.ToWorldXZ(new Utm33(pts[from].x, pts[from].y));
        }

        /// <summary>Step 70: wait for the overlays, plan; each run: placed and sent off, throttle 0.3 s, brake until it stands and 2 s more.</summary>
        static void BrakeTick(double now)
        {
            if (!brakeOverlaysIn) { if (!ContinuityReady(now)) return; brakeOverlaysIn = true; BrakePlan(); brakeStage = 0; return; }
            if (game.Phase != Phase.Racing)
            {
                if (game.Hud != null && game.Hud.WelcomeVisible) game.Hud.WelcomeVisible = false;
                if (game.Phase == Phase.Intro) game.StartEngine();
                return;
            }
            var ctl = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
            ref var s = ref ctl.State;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            switch (brakeStage)
            {
                case 0:   // next run
                {
                    TouchInput.Release();
                    if (brakeRuns.Count == 0)
                    {
                        string head = FormattableString.Invariant($"brake_runs {brakeCount}\nbrake_fail {brakeFails} (more than {BrakeFailM:0} m from 50 km/h to stand on the touch BRAKE, or no reverse)\nwinter_class_mismatch {brakeClassMismatch} (decks whose winter maintenance class in the game is not their own road's)\nskipped {brakeSkipped} (the car was not on a deck when the brake run began)\n");
                        File.WriteAllText(Path.Combine(outDir, "brake.txt"), head + brakeLog);
                        Debug.Log("PreviewShots brake: " + head + brakeLog);
                        Finish(0); return;
                    }
                    var (name, at, yaw) = brakeRuns.Dequeue();
                    brakeName = name; brakeFrom = at;
                    ctl.ResetTo(at, yaw);
                    float v0 = 50f / 3.6f;
                    s.Vel = Rally.Vehicle.CarSim.Forward(yaw) * v0; Rally.Vehicle.CarSim.SyncBodyVelocity(ref s); s.Speed = v0;
                    TouchInput.Throttle = true;
                    brakeT0 = now; brakeStage = 1;
                    brakeFrames = brakeAir = 0; brakeLiftMax = float.MinValue; brakeLiftMin = float.MaxValue; brakeStopM = -1;
                    return;
                }
                case 1:   // throttle 0.3 s
                    if (now - brakeT0 < 0.3) return;
                    if (!OnADeck(s.Pos, out _))
                    {
                        // Not on a deck after the start (an unloaded tile, the countdown's own placement): left out, not counted.
                        brakeLog.Append(FormattableString.Invariant($"{brakeName} skipped: not on a deck 0.3 s after the start ({s.SpeedKmh:0} km/h)\n"));
                        brakeSkipped++; TouchInput.Release(); brakeStage = 0; return;
                    }
                    TouchInput.Throttle = false; TouchInput.Brake = true;
                    brakeStartXZ = s.Pos.xz; brakeStartKmh = s.SpeedKmh; brakeT0 = now; brakeStage = 2;
                    brakeClass = WinterClassCheck(s.Pos);
                    return;
                case 2:   // braking: until it stands (or 8 s)
                {
                    brakeFrames++; if (!s.Grounded) brakeAir++;
                    float lift = s.Pos.y - world.HeightAt(s.Pos.xz);
                    if (brakeSpec != null) BrakeTrace(ctl, lift);
                    brakeLiftMax = math.max(brakeLiftMax, lift); brakeLiftMin = math.min(brakeLiftMin, lift);
                    if (s.SpeedKmh < 0.5f || s.Gear == Rally.Vehicle.CarSim.Reverse || now - brakeT0 > 8)
                    {
                        brakeStopM = s.SpeedKmh < 3f || s.Gear == Rally.Vehicle.CarSim.Reverse ? math.distance(s.Pos.xz, brakeStartXZ) : float.PositiveInfinity;
                        brakeStopAt = now; brakeStage = 3; brakeFrom = s.Pos.xz;
                    }
                    return;
                }
                case 3:   // brake held 2 s more: the car reverses
                {
                    if (brakeSpec != null) BrakeTrace(ctl, s.Pos.y - world.HeightAt(s.Pos.xz));
                    if (now - brakeStopAt < 2.0) return;
                    TouchInput.Release();
                    var fwd = Rally.Vehicle.CarSim.Forward(s.Yaw);
                    float back = -math.dot(s.Pos.xz - brakeFrom, fwd);
                    bool fail = !(brakeStopM <= BrakeFailM) || back < 0.5f;
                    brakeCount++; if (fail) brakeFails++;
                    if (brakeClass.Contains("MISMATCH")) brakeClassMismatch++;
                    var ll = Proj.ToLatLon(FloatingOrigin.ToUtm(brakeStartXZ));
                    string line = FormattableString.Invariant($"{brakeName} {ll.Lat:0.00000},{ll.Lon:0.00000} {math.degrees(s.Yaw):0} {brakeStartKmh:0} {brakeStopM:0.0} {(brakeFrames > 0 ? (float)brakeAir / brakeFrames : 0):0.00} {brakeLiftMin:0.00} {brakeLiftMax:0.00} {back:0.0} {(fail ? "FAIL" : "ok")} {ctl.Winter} {ctl.Tyres} {brakeClass}");
                    brakeLog.Append(line).Append('\n');
                    Debug.Log("PreviewShots brake: " + line);
                    if (fail || brakeSpec != null) { cam.targetTexture = rt; cam.Render(); Save($"brake_{brakeName}"); }
                    brakeStage = 0;
                    return;
                }
            }
        }
    }
}
