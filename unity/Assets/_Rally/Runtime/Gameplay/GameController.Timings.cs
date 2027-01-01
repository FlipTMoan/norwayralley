using System;
using System.Collections.Generic;
using System.Text;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Gameplay
{
    /// <summary>
    /// What takes time on this device, in the LOG and in the debug text the player copies (owner 2026-12-27; Core/FrameTimes.cs): every <see cref="TimingsS"/> s of driving
    /// one line, a line for a picture over 0.1 s (at most one in <see cref="SlowLineS"/> s), and one line per step of the start.
    /// </summary>
    public sealed partial class GameController
    {
        const float TimingsS = 10f, SlowLineS = 5f;
        readonly FrameTimes.Sum driving = new FrameTimes.Sum(), startStep = new FrameTimes.Sum();
        float drivingUntil, nextSlowLine, stepAt; string stepName, timingsLine, madeLine;   // madeLine: what the page made outside the game's memory (lib/made.js)
        readonly List<string> startSteps = new List<string>(), slowPictures = new List<string>();

        void StartTimings()
        {
            FrameTimes.On = true; FrameTimes.Calibrate(); GpuTimer.Init(); ProbeLoop.Install();
            RallyLog.Info(FormattableString.Invariant($"start-up: {GpuTimer.PageSeconds:0.0} s since the page was opened, {Time.realtimeSinceStartup:0.0} of them the engine starting"));
        }

        /// <summary>The start's wait now (<see cref="loadWait"/>), null: none. Each step gets its line when the next begins.</summary>
        void StartStep(string name)
        {
            if (name == stepName) return;
            float now = Time.realtimeSinceStartup;
            if (stepName != null && now - stepAt >= 0.05f)   // a step that did not wait has no line
            {
                string most = startStep.Most(4, 1000, 0.1, " s");
                string line = FormattableString.Invariant($"{now - stepAt:0.0} s {stepName}") + (startStep.TotalMs > 0 ? FormattableString.Invariant($" (the game at work {startStep.LoopMs / 1000:0.0} s") + (most.Length > 0 ? ", most: " + most : "") + ")" : "");
                startSteps.Add(line); RallyLog.Info("start-up: " + line);
            }
            stepName = name; stepAt = now; startStep.Clear();
        }

        /// <summary>The car is on the road.</summary>
        void StartDone()
        {
            StartStep(null);
            string line = FormattableString.Invariant($"{Time.realtimeSinceStartup - loadStarted:0.0} s in all until the car stood on the road");
            startSteps.Add(line); RallyLog.Info("start-up: " + line);
            GcPace.Driving(nearDetail);
        }

        /// <summary>Every picture, right after its time is counted.</summary>
        void TimingsTick()
        {
            GcPace.Tick();
            bool drives = flow.Phase == Phase.Racing && car != null;
            float now = Time.unscaledTime;
            if (now >= nextSlowLine)
            {
                string slow = FrameTimes.TakeSlow();
                if (slow != null)
                {
                    nextSlowLine = now + SlowLineS; RallyLog.Info(slow);
                    if (slowPictures.Count == 3) slowPictures.RemoveAt(0);
                    slowPictures.Add(slow);
                }
            }
            if (!drives) { drivingUntil = 0f; FrameTimes.Into = stepName != null ? startStep : null; return; }
            if (drivingUntil == 0f) { drivingUntil = now + TimingsS; driving.Clear(); GpuTimer.Take(); FrameTimes.Into = driving; return; }
            if (now < drivingUntil) return;
            if (timingsLine == null) { FrameTimes.Calibrate(); RallyLog.Info(FrameTimes.CostLine); }   // once: what the timers themselves cost here
            timingsLine = FrameTimes.Line(driving, GpuTimer.Take(), GpuTimer.Why,
                FormattableString.Invariant($"memory: {UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() >> 20} of {UnityEngine.Profiling.Profiler.GetMonoHeapSizeLong() >> 20} MB of the game's heap in use") + (WebHeap.UsedMB > 0 ? $", {WebHeap.UsedMB} MB of the page's" : ""));
            RallyLog.Info(timingsLine);
            madeLine = BrowserDom.MadeText(false); if (madeLine.Length > 0) RallyLog.Info(madeLine);
            drivingUntil = now + TimingsS; driving.Clear();
        }

        /// <summary>For the debug text (GameController.Debug.cs).</summary>
        string TimingsDebug()
        {
            var sb = new StringBuilder("[timings]\n");
            sb.Append(timingsLine ?? "timings: none yet, the first after 10 s of driving").Append('\n');
            if (!string.IsNullOrEmpty(madeLine)) sb.Append(madeLine).Append('\n');
            if (GcPace.Last != null) sb.Append(GcPace.Last).Append('\n');
            foreach (var s in slowPictures) sb.Append(s).Append('\n');
            foreach (var s in startSteps) sb.Append("start-up: ").Append(s).Append('\n');
            return sb.Append(FrameTimes.CostLine).Append('\n').ToString();
        }
    }
}
