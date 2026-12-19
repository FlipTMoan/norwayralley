using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using Rally.Core;
using Rally.Gameplay;
using Rally.World;
using Unity.Mathematics;
using UnityEngine;

namespace Rally.Editor
{
    /// <summary>
    /// <c>-previewStream [-previewDrive SECONDS] [-previewDriveKmh K]</c>: the streaming survey of a drive. From play start: the time
    /// to the start screen (Intro: the start buffer is met), then START ENGINE at once (a player who does not wait) and a glide
    /// along the stage line at exactly K km/h (default 200) for SECONDS (default 120). Every frame while racing: how far ahead
    /// along the line the world is ready — coarse ground, and roads shown (drawn and carved) — and whether the tiles around the car
    /// (its coarse tile and every coarse tile within 300 m) have their roads shown. Near-misses: ready distance under 300 m;
    /// stalls: the car on a tile without ground or with its roads not shown. Frame times p50/p95/p99/max and the 10 worst frames
    /// with their FrameProbe sections. Writes DIR/stream.txt; the game's own estimate (GameController.StreamReport, if present) too.
    /// </summary>
    public static partial class PreviewShots
    {
        static bool streamSurvey;
        static int streamStep;
        static double streamT0, introT, racingT, racingWall, nextStreamLog;
        static float minGround = float.PositiveInfinity, minRoads = float.PositiveInfinity;
        static int nearMiss, stallGround, stallRoads, aroundMissing, racingFrames, holdFrames, stops;
        static double heldSecs, cappedSecs, slowSecs, lastSampleT = -1;
        static float lowestV = float.PositiveInfinity, lowestCap = float.PositiveInfinity;
        static bool inStop;
        static bool inNear;
        static readonly List<float> readyAhead = new List<float>();
        static readonly StringBuilder streamLog = new StringBuilder();
        static float startS = -1;

        static void StreamArgs(string[] args)
        {
            streamSurvey = Array.IndexOf(args, "-previewStream") >= 0;
            if (!streamSurvey) return;
            glide = true;
            if (Arg(args, "-previewDriveKmh") == null) driveKmh = 200f;
            if (driveSecs <= 0) driveSecs = 120f;
        }

        static object GameField(string name) => typeof(GameController).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(game);

        static void StreamTick(double now)
        {
            if (!UnityEditor.EditorApplication.isPlaying) return;
            if (streamT0 == 0) streamT0 = now;
            double t = now - streamT0;
            if (game == null) game = UnityEngine.Object.FindAnyObjectByType<GameController>();
            if (game == null) return;
            world = (TileWorld)GameField("world");
            var inv = CultureInfo.InvariantCulture;
            switch (streamStep)
            {
                case 0:
                    if (t > 300) { Fail("no start screen in 300 s"); return; }
                    if (t >= nextStreamLog && world != null)
                    {
                        // The loading timeline: the start tile and its neighbours (ground / roads drawn / shown and carved), the queues.
                        nextStreamLog = t + 2;
                        var carved = (HashSet<TileKey>)GameField("roadsCarved");
                        var anchor = (Utm33)GameField("anchor");
                        var c = TileKey.At(TileKind.Coarse, anchor);
                        int ground = 0, shown = 0;
                        for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { var k = new TileKey(TileKind.Coarse, c.I + di, c.J + dj); if (world.Scheduler.IsReady(k)) ground++; if (carved != null && carved.Contains(k)) shown++; }
                        var rep = typeof(GameController).GetMethod("StreamReport", BindingFlags.Public | BindingFlags.Instance)?.Invoke(game, null) as string;
                        streamLog.Append(string.Format(inv, "{0,6:0.0} s loading: start 3x3 ground {1}/9 shown {2}/9, recarve queue {3}, results {4}, status {5}{6}\n", t, ground, shown, world.RecarvePending,
                            ((System.Collections.ICollection)GameField("results")).Count, GameField("status"), rep != null ? " | " + rep : ""));
                    }
                    if (game.Phase != Phase.Intro) return;
                    nextStreamLog = 0;
                    introT = t;
                    Debug.Log(string.Format(inv, "PreviewShots stream: start screen after {0:0.0} s", t));
                    var carc = UnityEngine.Object.FindAnyObjectByType<Rally.Vehicle.CarController>();
                    carc.Driver = new Rally.Vehicle.ScriptedDriver { TargetKmh = driveKmh };
                    glideCar = carc; glideS = -1; glideDir = math.normalizesafe(((float3)carc.transform.forward).xz); HookGlide(true);
                    // The first-drive welcome card pauses the game until a key closes it (tasks/lessons.md 2026-12-18): seen already.
                    Rally.Geo.BrowserDom.LocalSet(WelcomeCard.StorageKey, "1");
                    game.StartEngine();
                    streamStep = 1;
                    return;
                case 1:
                    if (game.Phase != Phase.Racing) return;
                    racingT = t; racingWall = now;
                    FrameProbe.SpikeMs = 20f;
                    FrameProbe.Begin();
                    world?.ResetLead();
                    streamStep = 2;
                    return;
                case 2:
                    StreamSample(t);
                    if (now - racingWall < driveSecs) return;
                    StreamFinish(t);
                    return;
            }
        }

        static int lastSampledFrame;

        static void StreamSample(double t)
        {
            if (Time.frameCount == lastSampledFrame) return;
            lastSampledFrame = Time.frameCount;
            racingFrames++;
            var route = (Rally.Track.IRoute)GameField("route");
            var carved = (HashSet<TileKey>)GameField("roadsCarved");
            if (route == null || carved == null || glideCar == null) return;
            double sdt = lastSampleT < 0 ? 0 : t - lastSampleT; lastSampleT = t;
            if (GameField("holding") is bool h && h) { holdFrames++; heldSecs += sdt; }
            // The glide's speed (PreviewShots.GlideSpeed): a stop is under 2 km/h; capped while the governor limits it.
            if (t - racingT > 3)
            {
                float gv = glideV < 0f ? driveKmh / 3.6f : glideV;
                lowestV = math.min(lowestV, gv);
                bool stop = gv < 2f / 3.6f;
                if (stop && !inStop) { stops++; streamLog.Append(string.Format(CultureInfo.InvariantCulture, "{0,6:0.0} s STOP (loading)\n", t)); }
                inStop = stop;
                if (gv < driveKmh / 3.6f - 1f) slowSecs += sdt;
                if (governorField?.GetValue(glideCar.State) is float g && g > 0f) { cappedSecs += sdt; lowestCap = math.min(lowestCap, g); }
            }
            var pos = glideCar.State.Pos.xz;
            bool free = route.Free;   // free drive: straight on along the glide's heading, as the game's own check
            float s = free ? 0f : glideS >= 0 ? glideS : route.Nearest(pos, 200f).S;   // the glide's own place: Nearest jumps where an endless line comes back
            if (startS < 0) startS = s;
            bool Ground(TileKey k) => world.Scheduler.IsReady(k);
            bool Roads(TileKey k) => carved.Contains(k);
            float ground = float.NaN, roadsD = float.NaN;
            for (float d = 0; d <= 3000f && (free || s + d < route.Length); d += 25f)
            {
                var k = TileKey.At(TileKind.Coarse, FloatingOrigin.ToUtm(free ? pos + glideDir * d : route.SampleAtDistance(s + d).XZ));
                if (float.IsNaN(ground) && !Ground(k)) ground = d;
                if (float.IsNaN(roadsD) && !Roads(k)) roadsD = d;
                if (!float.IsNaN(ground) && !float.IsNaN(roadsD)) break;
            }
            if (float.IsNaN(ground)) ground = 3000f;
            if (float.IsNaN(roadsD)) roadsD = 3000f;
            readyAhead.Add(roadsD);
            minGround = math.min(minGround, ground); minRoads = math.min(minRoads, roadsD);
            if (ground <= 0f) stallGround++;
            if (roadsD <= 0f) stallRoads++;
            bool near = roadsD < 300f;
            if (near && !inNear) { nearMiss++; streamLog.Append(string.Format(CultureInfo.InvariantCulture, "{0,6:0.0} s near-miss: roads ready {1:0} m ahead, ground {2:0} m (s {3:0})\n", t, roadsD, ground, s)); }
            inNear = near;
            var u = FloatingOrigin.ToUtm(pos);
            bool around = true;
            for (int dj = -1; dj <= 1; dj++)
                for (int di = -1; di <= 1; di++)
                {
                    var k = TileKey.At(TileKind.Coarse, new Utm33(u.E + di * 300.0, u.N + dj * 300.0));
                    if (!Roads(k)) around = false;
                }
            if (!around) aroundMissing++;
            if (t >= nextStreamLog)
            {
                nextStreamLog = t + 5;
                var rep = typeof(GameController).GetMethod("StreamReport", BindingFlags.Public | BindingFlags.Instance)?.Invoke(game, null) as string;
                streamLog.Append(string.Format(CultureInfo.InvariantCulture, "{0,6:0.0} s s {1,6:0} ground ahead {2,5:0} roads ahead {3,5:0}{4}\n", t, s, ground, roadsD, rep != null ? " | " + rep : ""));
            }
        }

        static void StreamFinish(double t)
        {
            var inv = CultureInfo.InvariantCulture;
            FrameProbe.End();
            var sb = new StringBuilder();
            sb.Append(string.Format(inv, "# {0:yyyy-MM-dd HH:mm} UTC  {1}  glide {2:0} km/h for {3:0} s, main thread x{4:0.#} slower (-previewCpuSlow)\n", DateTime.UtcNow, query, driveKmh, driveSecs, cpuSlow));
            sb.Append(string.Format(inv, "start screen (buffer met) {0:0.0} s after play; racing at {1:0.0} s\n", introT, racingT));
            sb.Append(string.Format(inv, "driven {0:0} m along the line; racing frames sampled {1}\n", glideOdo, racingFrames));
            var ra = new List<float>(readyAhead); ra.Sort();
            float P(List<float> l, float p) => l.Count == 0 ? float.NaN : l[Math.Min(l.Count - 1, Math.Max(0, (int)Math.Ceiling(p * l.Count) - 1))];
            sb.Append(string.Format(inv, "roads ready ahead: min {0:0} p5 {1:0} median {2:0} m; ground ready ahead min {3:0} m\n", minRoads, P(ra, 0.05f), P(ra, 0.5f), minGround));
            sb.Append(string.Format(inv, "near-misses (roads < 300 m ahead) {0}; frames on a tile without ground {1}, with roads not shown {2}; frames with a tile within 300 m of the car without roads shown {3}; LOADING AHEAD hold frames {4}\n", nearMiss, stallGround, stallRoads, aroundMissing, holdFrames));
            sb.Append(string.Format(inv, "car: stops for loading {0}; held (LOADING AHEAD) {1:0.0} s; capped {2:0.0} s, lowest cap {3:0} km/h; below {4:0} km/h for {5:0.0} s, lowest {6:0} km/h; average {7:0} km/h over the racing time\n",
                stops, heldSecs, cappedSecs, float.IsPositiveInfinity(lowestCap) ? -1 : lowestCap * 3.6f, driveKmh, slowSecs, float.IsPositiveInfinity(lowestV) ? -1 : lowestV * 3.6f, glideOdo / Math.Max(1.0, t - racingT) * 3.6));
            if (GameField("deferredForRoads") is int dfr) sb.Append("scenery overlays put back behind waiting roads: " + dfr + "\n");
            var gov = typeof(GameController).GetMethod("GovernorReport", BindingFlags.Public | BindingFlags.Instance)?.Invoke(game, null) as string;
            if (gov != null) sb.Append("governor: " + gov + "\n");
            sb.Append("lead: " + world.LeadReport() + "\n");
            sb.Append("frames: " + FrameProbe.Summary() + "\n");
            var rep = typeof(GameController).GetMethod("StreamReport", BindingFlags.Public | BindingFlags.Instance)?.Invoke(game, null) as string;
            if (rep != null) sb.Append("estimate: " + rep + "\n");
            sb.Append("# 10 worst frames (FrameProbe sections; '.' nested)\n");
            var spikes = new List<string>(FrameProbe.Spikes);
            spikes.Sort((a, b) => float.Parse(b.Substring(0, 6), inv).CompareTo(float.Parse(a.Substring(0, 6), inv)));
            for (int i = 0; i < spikes.Count && i < 10; i++) sb.Append(spikes[i]).Append('\n');
            // What dominates the slow frames: the largest section of every frame over 33 ms (and over 20 ms), counted.
            foreach (var limit in new[] { 33f, 20f })
            {
                var by = new Dictionary<string, int>();
                int n = 0;
                foreach (var line in FrameProbe.Spikes)
                {
                    if (float.Parse(line.Substring(0, 6), inv) <= limit) continue;
                    n++;
                    string best = "other"; double bestMs = 0;
                    var parts = line.Substring(line.IndexOf(':') + 1).Split('|')[0].Split(' ');
                    for (int i = 0; i + 1 < parts.Length; i++)
                    {
                        if (parts[i].Length == 0 || char.IsDigit(parts[i][0]) || parts[i] == "world.update" || parts[i] == "apply.coarse" || parts[i] == "signs.update" || parts[i] == ".recarve") continue;
                        var num = parts[i + 1].Split('×')[0];
                        if (double.TryParse(num, NumberStyles.Float, inv, out var ms) && ms > bestMs) { bestMs = ms; best = parts[i]; }
                    }
                    by.TryGetValue(best, out var c); by[best] = c + 1;
                }
                var list = new List<KeyValuePair<string, int>>(by); list.Sort((x, y) => y.Value.CompareTo(x.Value));
                sb.Append(string.Format(inv, "# frames over {0:0} ms: {1}, by their largest section:", limit, n));
                foreach (var kv in list) sb.Append(' ').Append(kv.Key).Append(' ').Append(kv.Value);
                sb.Append('\n');
            }
            sb.Append("# section totals while racing (ms, calls)\n");
            var tot = new List<KeyValuePair<string, (double ms, int calls)>>(FrameProbe.Totals);
            tot.Sort((a, b) => b.Value.ms.CompareTo(a.Value.ms));
            foreach (var kv in tot) sb.Append(string.Format(inv, "{0,-24} {1,9:0} {2,8}\n", kv.Key, kv.Value.ms, kv.Value.calls));
            sb.Append("# timeline\n").Append(streamLog);
            File.WriteAllText(Path.Combine(outDir, "stream.txt"), sb.ToString());
            Debug.Log("PreviewShots stream:\n" + sb);
            Finish(0);
        }
    }
}
