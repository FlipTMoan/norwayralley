using System;
using System.Collections.Generic;
using System.Diagnostics;
using Rally.Core;
using UnityEngine.LowLevel;

namespace Rally.Gameplay
{
    /// <summary>
    /// Timers in Unity's player loop, always on: the whole loop of a picture (<see cref="FrameTimes.Loop"/>), each of its phases (EarlyUpdate, Update, PostLateUpdate …)
    /// and the steps the game has a name for (its own scripts, the loading steps, drawing), as nested <see cref="FrameProbe"/> sections, and the graphics chip's timer round
    /// it all (<see cref="GpuTimer"/>). With <c>?probe</c> also every other step over <see cref="SlowStepMs"/>, so a slow frame's "other" (rendering, shader compiles, the
    /// async continuations) is placed.
    /// </summary>
    static class ProbeLoop
    {
        struct Marker { }
        static bool installed;
        /// <summary><c>?probe</c>: name every slow step of the loop.</summary>
        public static bool EveryStep;
        const double SlowStepMs = 20;
        static long loopAt;

        static string Named(string step) => step switch
        {
            "FinishFrameRendering" => FrameTimes.Draw, "ScriptRunBehaviourLateUpdate" => FrameTimes.Late, "ScriptRunBehaviourUpdate" => FrameTimes.Scripts,
            "ScriptRunDelayedTasks" => FrameTimes.Tasks, "PhysicsFixedUpdate" => FrameTimes.Physics, _ => null,
        };

        public static void Install()
        {
            if (installed) return;
            installed = true;
            var root = PlayerLoop.GetCurrentPlayerLoop();
            var phases = root.subSystemList;
            for (int i = 0; i < phases.Length; i++)
            {
                string name = "." + "loop." + phases[i].type.Name;   // one string per phase: FrameProbe compares names by reference
                long t0 = 0, ts = 0;
                var subs = phases[i].subSystemList ?? new PlayerLoopSystem[0];
                var list = new List<PlayerLoopSystem>(subs.Length * 2 + 4);
                if (i == 0) list.Add(Step(() => { loopAt = Stopwatch.GetTimestamp(); GpuTimer.Begin(); }));
                list.Add(Step(() => t0 = ts = FrameProbe.Start()));
                for (int k = 0; k < subs.Length; k++)
                {
                    string named = Named(subs[k].type.Name), sub = "." + phases[i].type.Name + "." + subs[k].type.Name;
                    if (named != null) { long tn = 0; list.Add(Step(() => tn = FrameProbe.Start())); list.Add(subs[k]); list.Add(Step(() => FrameProbe.Stop(named, tn))); }
                    else list.Add(subs[k]);
                    // Each step of the phase, named only when it took over SlowStepMs (64 sections a frame at most).
                    if (EveryStep) list.Add(Step(() => { long now = FrameProbe.Start(); if (ts != 0 && (now - ts) * 1000.0 / Stopwatch.Frequency > SlowStepMs) FrameProbe.Stop(sub, ts); ts = now; }));
                }
                list.Add(Step(() => FrameProbe.Stop(name, t0)));
                if (i == phases.Length - 1) list.Add(Step(() => { GpuTimer.End(); if (loopAt != 0) FrameTimes.Loop(loopAt); }));
                phases[i].subSystemList = list.ToArray();
            }
            root.subSystemList = phases;
            PlayerLoop.SetPlayerLoop(root);
        }

        static PlayerLoopSystem Step(PlayerLoopSystem.UpdateFunction f) => new PlayerLoopSystem { type = typeof(Marker), updateDelegate = f };
    }
}
