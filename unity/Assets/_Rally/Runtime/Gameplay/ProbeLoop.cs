using System.Collections.Generic;
using Rally.Core;
using UnityEngine.LowLevel;

namespace Rally.Gameplay
{
    /// <summary>
    /// <c>?probe</c>: the time of each top-level phase of Unity's player loop (EarlyUpdate, Update, PreLateUpdate, PostLateUpdate
    /// with the rendering …) as nested <see cref="FrameProbe"/> sections (".loop.Update" …), so a slow frame's "other" (what the
    /// game's own sections do not cover: rendering, shader compiles, other scripts, the async continuations) is placed.
    /// </summary>
    static class ProbeLoop
    {
        struct Marker { }
        static bool installed;
        const double SlowStepMs = 20;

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
                var list = new List<PlayerLoopSystem>(subs.Length * 2 + 2);
                list.Add(new PlayerLoopSystem { type = typeof(Marker), updateDelegate = () => t0 = ts = FrameProbe.Start() });
                for (int k = 0; k < subs.Length; k++)
                {
                    // Each step of the phase, named only when it took over SlowStepMs (64 sections a frame at most).
                    string sub = "." + phases[i].type.Name + "." + subs[k].type.Name;
                    list.Add(subs[k]);
                    list.Add(new PlayerLoopSystem { type = typeof(Marker), updateDelegate = () => { long now = FrameProbe.Start(); if (ts != 0 && (now - ts) * 1000.0 / System.Diagnostics.Stopwatch.Frequency > SlowStepMs) FrameProbe.Stop(sub, ts); ts = now; } });
                }
                list.Add(new PlayerLoopSystem { type = typeof(Marker), updateDelegate = () => FrameProbe.Stop(name, t0) });
                phases[i].subSystemList = list.ToArray();
            }
            root.subSystemList = phases;
            PlayerLoop.SetPlayerLoop(root);
        }
    }
}
