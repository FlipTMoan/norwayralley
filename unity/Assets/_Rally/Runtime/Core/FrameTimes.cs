using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;

namespace Rally.Core
{
    /// <summary>
    /// What takes time on the player's own device (owner 2026-12-27: "add timers in code, and show timings in the log"): the sections the game wraps in
    /// <see cref="FrameProbe.Start"/> / <see cref="FrameProbe.Stop"/>, always on in the game, summed per section without allocating. A section counts its own time only, what
    /// runs inside it counts for itself, so the parts add up to the whole. The report is in plain words: how long a picture takes, how much of that the game works, how much
    /// goes to drawing calls, and how much passes outside the game. That last part is the browser, the graphics chip or the wait for the screen; which of them only
    /// the graphics chip's own timer can say (Gameplay/GpuTimer.cs), so nothing here is called graphics time.
    /// </summary>
    public static class FrameTimes
    {
        /// <summary>On in the game (GameController.Timings.cs); off in tools and tests that ask for nothing.</summary>
        public static bool On;
        /// <summary>A picture slower than this (ms) is named by its culprit.</summary>
        public const float SlowMs = 100f;
        /// <summary>A picture later than this (s) was a hidden page or a stopped phone, not work.</summary>
        public const float AwayS = 5f;
        const int MaxSections = 192, MaxFrames = 1200, Depth = 64;

        static readonly string[] names = new string[MaxSections];
        static readonly double[] own = new double[MaxSections];   // this picture, ms
        static int count, hint, thread = -1, calls;
        // Sections already ended in this picture and not yet inside a longer one: start and length.
        static readonly long[] endedAt = new long[Depth]; static readonly double[] endedMs = new double[Depth]; static int ended;
        static double loopMs;
        static readonly double tickMs = 1000.0 / Stopwatch.Frequency;

        /// <summary>Sums over a time: ten seconds of driving, a step of the start.</summary>
        public sealed class Sum
        {
            internal readonly double[] Ms = new double[MaxSections]; readonly float[] frames = new float[MaxFrames], sorted = new float[MaxFrames];
            public int Frames { get; private set; }
            public double TotalMs { get; private set; }
            /// <summary>Of it inside Unity's loop: the game and the engine at work on the page's own thread.</summary>
            public double LoopMs { get; private set; }
            internal void Add(float ms, double loop)
            {
                frames[Frames % MaxFrames] = ms; Frames++; TotalMs += ms; LoopMs += Math.Min(loop, ms);
                for (int i = 0; i < count; i++) Ms[i] += own[i];
            }
            public void Clear() { Frames = 0; TotalMs = LoopMs = 0; Array.Clear(Ms, 0, Ms.Length); }
            public float AvgMs => Frames == 0 ? 0f : (float)(TotalMs / Frames);
            public float P95Ms
            {
                get
                {
                    int n = Math.Min(Frames, MaxFrames); if (n == 0) return 0f;
                    Array.Copy(frames, sorted, n); Array.Sort(sorted, 0, n);
                    return sorted[Math.Min(n - 1, (int)Math.Ceiling(0.95 * n) - 1)];
                }
            }
            /// <summary>A section's own time, ms in all.</summary>
            public double Of(string name) { for (int i = 0; i < count; i++) if (names[i] == name) return Ms[i]; return 0; }

            /// <summary>The <paramref name="n"/> sections that took most, as "words 3.1", divided by <paramref name="per"/>, none under <paramref name="least"/>.</summary>
            public string Most(int n, double per, double least, string unit = "", bool engineToo = true)
            {
                var by = new Dictionary<string, double>();   // sections of the same words are one thing to the reader
                for (int i = 0; i < count; i++) if (engineToo || !Engine(names[i])) { by.TryGetValue(Words(names[i]), out double v); by[Words(names[i])] = v + Ms[i]; }
                var list = new List<KeyValuePair<string, double>>(by); list.Sort((a, b) => b.Value.CompareTo(a.Value));
                var sb = new StringBuilder();
                for (int i = 0; i < Math.Min(n, list.Count) && list[i].Value / per >= least; i++) sb.Append(sb.Length > 0 ? ", " : "").Append(list[i].Key).Append(FormattableString.Invariant($" {list[i].Value / per:0.0}")).Append(unit);
                return sb.ToString();
            }
        }

        /// <summary>Where each picture is added now; null: nowhere (the start screen, a pause).</summary>
        public static Sum Into;

        /// <summary>Pictures over <see cref="SlowMs"/> since <see cref="TakeSlow"/>, and the slowest of them.</summary>
        static int slow; static float slowMs; static double slowLoop, slowOwn; static string slowName;

        public static void Stop(string name, long t0, long now)
        {
#if !UNITY_WEBGL || UNITY_EDITOR
            if (Thread.CurrentThread.ManagedThreadId != thread) return;   // a source read on another thread (the editor): no part of the picture
#endif
            double ms = (now - t0) * tickMs, inner = 0;
            while (ended > 0 && endedAt[ended - 1] >= t0) inner += endedMs[--ended];
            if (ended < Depth) { endedAt[ended] = t0; endedMs[ended++] = ms; }
            calls++;
            int i = hint < count && (object)names[hint] == name ? hint : 0;
            for (; i < count; i++) if ((object)names[i] == name) break;
            if (i == count) { if (count == MaxSections) return; names[count++] = name; }
            own[i] += Math.Max(0, ms - inner); hint = i + 1;
        }

        /// <summary>Unity's loop of a picture took this long, from its first step to its last (Gameplay/ProbeLoop.cs).</summary>
        public static void Loop(long t0) => loopMs += (Stopwatch.GetTimestamp() - t0) * tickMs;

        /// <summary>Once a picture, with the time since the last one.</summary>
        public static void EndFrame(float seconds)
        {
            if (!On) return;
            thread = Thread.CurrentThread.ManagedThreadId;
            long t0 = Stopwatch.GetTimestamp(); float ms = seconds * 1000f;
            if (seconds < AwayS)
            {
                if (ms > SlowMs)
                {
                    slow++;
                    if (ms > slowMs)
                    {
                        int best = 0; for (int i = 1; i < count; i++) if (own[i] > own[best]) best = i;
                        slowMs = ms; slowLoop = Math.Min(loopMs, ms); slowName = count > 0 ? names[best] : null; slowOwn = count > 0 ? own[best] : 0;
                    }
                }
                Into?.Add(ms, loopMs);
            }
            Array.Clear(own, 0, count); ended = 0; loopMs = 0; hint = 0;
            costFrames++; costCalls += calls; calls = 0; costMs += (Stopwatch.GetTimestamp() - t0) * tickMs;
        }

        /// <summary>A line about the slowest picture over <see cref="SlowMs"/> since the last call, or null.</summary>
        public static string TakeSlow()
        {
            if (slow == 0) return null;
            string s = FormattableString.Invariant($"slow frame: {slowMs:0} ms");
            if (slowLoop > 0 && slowMs - slowLoop > slowLoop) s += FormattableString.Invariant($", {slowMs - slowLoop:0} of them outside the game (browser, graphics chip or screen)");
            if (slowName != null && slowOwn >= 5) s += FormattableString.Invariant($", most of the game's part in {Words(slowName)}, {slowOwn:0} ms");
            if (slow > 1) s += $"; {slow - 1} more over {SlowMs:0} ms since the last such line";
            slow = 0; slowMs = 0; slowName = null; slowOwn = slowLoop = 0;
            return s;
        }

        /// <summary>Driving, in one line. <paramref name="gpuMs"/>: the graphics chip's time a picture by its own timer; NaN: not measured, <paramref name="gpuWhy"/> says why.</summary>
        public static string Line(Sum s, float gpuMs, string gpuWhy, string memory = null)
        {
            if (s.Frames == 0) return "timings: no frames yet";
            double n = s.Frames, avg = s.AvgMs, loop = s.LoopMs / n, draw = s.Of(Draw) / n, engine = 0;
            for (int i = 0; i < count; i++) if (Engine(names[i]) && names[i] != Draw) engine += s.Ms[i] / n;
            double game = Math.Max(0, loop - draw - engine);
            return FormattableString.Invariant($"timings: {1000 / Math.Max(avg, 0.01):0} frames a second, {avg:0.0} ms each, one in twenty over {s.P95Ms:0} ms | the game {game:0.0}, drawing calls {draw:0.0}, the engine {engine:0.0}, outside the game {Math.Max(0, avg - loop):0.0} (browser, graphics chip or screen)")
                 + (float.IsNaN(gpuMs) ? $" | graphics chip not measured: {gpuWhy}" : FormattableString.Invariant($" | graphics chip {gpuMs:0.0} ms, measured"))
                 + (memory != null ? " | " + memory : "") + $" | most: {s.Most(5, n, 0.05, "", false)}";
        }

        // ---- What the timers themselves cost ----

        static int costFrames; static long costCalls; static double costMs, pairMs;
        /// <summary>Times one start and stop, over some hundreds of them. Between two frames (the frame's own sums start again); at the start the browser still runs slow code, so the first driving line asks again.</summary>
        public static void Calibrate()
        {
            thread = Thread.CurrentThread.ManagedThreadId; int c = count; const int N = 500; long t0 = Stopwatch.GetTimestamp();
            for (int i = 0; i < N; i++) { long t = Stopwatch.GetTimestamp(); Stop(CalibrateName, t, Stopwatch.GetTimestamp()); }
            pairMs = (Stopwatch.GetTimestamp() - t0) * tickMs / N; count = c; names[c] = null; own[c] = 0; ended = 0; calls = 0; hint = 0;
        }
        const string CalibrateName = "calibrate";
        /// <summary>The timers' own cost a picture, ms: each start and stop as <see cref="Calibrate"/> timed it, and the sums at the end.</summary>
        public static double CostMs => costFrames == 0 ? 0 : costCalls / (double)costFrames * pairMs + costMs / costFrames;
        public static string CostLine => FormattableString.Invariant($"timers: {(costFrames == 0 ? 0 : costCalls / (double)costFrames):0} a frame, they cost {CostMs:0.000} ms");

        public static void Reset() { count = 0; hint = 0; ended = 0; calls = 0; loopMs = 0; slow = 0; slowMs = 0; slowName = null; costFrames = 0; costCalls = 0; costMs = 0; Into = null; Array.Clear(own, 0, own.Length); }

        // ---- Plain words ----

        /// <summary>The step in which the engine draws: it sorts what is seen and sends the drawing calls; it also waits there when the chip is behind.</summary>
        public const string Draw = ".loop.draw";
        static bool Engine(string name) => name.StartsWith(".loop.", StringComparison.Ordinal) && name != Late && name != Tasks && name != Scripts;
        public const string Late = ".loop.late", Tasks = ".loop.tasks", Scripts = ".loop.scripts", Physics = ".loop.physics";

        static readonly Dictionary<string, string> words = new Dictionary<string, string>
        {
            [Draw] = "drawing calls", [Late] = "the car, camera and people", [Tasks] = "loading steps", [Scripts] = "the rest of the game's code", [Physics] = "collisions",
            [".loop.FixedUpdate"] = "the car's physics", [".loop.PostLateUpdate"] = "the engine's end of the frame", [".loop.PreLateUpdate"] = "the engine's animations", [".loop.EarlyUpdate"] = "the engine's input", [".loop.Update"] = "the engine's updates",
            ["ui"] = "buttons, texts and maps", ["markers"] = "arrows, flags and gates", [".m.gate"] = "the finish gate", ["precar"] = "the start view",
            ["world.update"] = "the landscape", [".w.clipmap"] = "the landscape's rings", [".w.far"] = "the far mountains", [".w.dequeue"] = "new map squares", [".w.sched"] = "which map squares to load", [".w.points"] = "which map squares to load", [".w.tables"] = "the landscape's tables",
            [".w.tunnel"] = "the ground round tunnels", [".w.treecol"] = "trees to hit", [".w.fades"] = "fading in", [".w.wake"] = "waves behind the car", [".veg.render"] = "trees", [".nearwood"] = "planting the wood by the road", [".gpu.veg.setdata"] = "trees", [".gpu.veg.cull"] = "trees", [".scatter"] = "planting trees",
            [".gpu.carve"] = "roads cut into the ground", [".carve.coarse"] = "roads cut into the ground", [".carve.fine"] = "roads cut into the ground", [".roadside.banks"] = "snow banks", [".roadside.poles"] = "snow poles", [".recarve"] = "roads cut into the ground", [".tile.upload"] = "heights to the graphics chip", ["apply.coarse"] = "putting a map square in", ["apply.fine"] = "putting a fine map square in",
            ["dem.fine"] = "heights", ["dem.detail"] = "heights", ["dem.bundle"] = "heights", ["dem.decode"] = "heights", ["dem.resample"] = "heights", ["sr16.decode"] = "the forest map",
            ["osm.parse"] = "reading the map", ["osm.parse.roads"] = "reading the map's roads", ["bundle.osm"] = "reading the map", ["bundle.open"] = "opening map files", ["bundle.find"] = "finding what lies in a map square", ["bundle.tags"] = "the houses' heights and kinds", ["lights.masts"] = "street lamps joined to their posts", ["tubes.tags"] = "tunnels' names and shapes", ["roads.region"] = "putting road regions together", ["overlay.in"] = "putting a map square in", ["bundle.nvdb"] = "reading the road data", ["bundle.decode"] = "unpacking map data", ["unpack.take"] = "unpacking map data", ["bundle.unpack"] = "unpacking map data",
            [".ov.roads"] = "building roads", [".ov.network"] = "the road network's heights", [".ov.ribbon"] = "road surfaces", [".rb.junctions"] = "junctions", [".rb.rails"] = "rails", [".rb.kerbs"] = "kerbs", [".rb.roadside"] = "snow poles and banks",
            [".grade.runs"] = "building roads", [".grade.links"] = "building roads", [".grade.surface"] = "road surfaces' materials", [".ov.tunnels"] = "tunnels", [".ov.bridges"] = "bridges", [".ov.medians"] = "crash barriers", ["bridges.update"] = "bridges",
            [".ov.buildings"] = "houses", [".ov.collider"] = "houses to hit", [".ov.water"] = "lakes and rivers", [".ov.splat"] = "the ground's colours", [".ov.signs"] = "road signs", [".ov.signals"] = "traffic lights", [".ov.lights"] = "street lamps",
            ["signs.update"] = "road signs", [".signs.build"] = "road signs", [".signs.paint"] = "painting road signs", [".signs.upload"] = "painting road signs", [".signs.reseat"] = "road signs set on the ground again", [".signs.colliders"] = "signs to hit",
            [".lights"] = "street lamps", [".tsignals"] = "traffic lights", [".border"] = "border barriers", ["speedcams.update"] = "speed cameras", ["verges.update"] = "grass and flowers", [".verge.build"] = "planting grass and flowers", ["scenery.update"] = "fences, poles and piers", [".scenery.build"] = "fences, poles and piers",
            [".traffic"] = "traffic", [".traffic.draw"] = "drawing traffic", [".parked"] = "parked cars", [".people"] = "people", ["opp"] = "opponents", [".opp.sim"] = "opponents", [".opp.view"] = "opponents", [".works"] = "roadworks", [".trains"] = "trains", [".trains.load"] = "trains",
            ["birds.update"] = "birds", ["birds.song"] = "birdsong", [".birds.plan"] = "birds", ["trout.update"] = "trout", ["seamammals.update"] = "seals and whales", ["ships.update"] = "ships", ["boats.update"] = "boats", [".boats.build"] = "boats", ["farms.update"] = "farms", [".farms.plan"] = "farms", [".farms.pick"] = "farms", [".farms.herds"] = "farm animals",
            ["sports.update"] = "sports grounds", [".sports.build"] = "sports grounds", ["shops.update"] = "shops", [".shops.build"] = "shops", ["sights.update"] = "sights", [".sights.build"] = "sights", ["nature.update"] = "waterfalls and rocks", [".nature.rock"] = "waterfalls and rocks", [".nature.fall"] = "waterfalls and rocks", ["outside.sound"] = "sounds outside",
            ["load.world"] = "making the world", ["load.weather"] = "the weather", ["load.sources"] = "the map sources", [".cw.tileworld"] = "making the world", [".cw.clipveg"] = "making the world", [".cw.layers"] = "making the world", [".cw.style"] = "making the world",
        };
        public static bool HasWords(string name) => words.ContainsKey(name);
        /// <summary>A section in plain words; one without words keeps its name.</summary>
        public static string Words(string name) => words.TryGetValue(name, out var w) ? w : name.TrimStart('.');
    }
}
