using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Roads;
using Rally.Tests.Geo;
using Rally.World;
using UnityEngine;

namespace Rally.Tests.Edit.Core
{
    /// <summary>Waits that end in the web build too (2 Jan 2027, <see cref="Wait"/>): there <c>Task.Delay</c> never does, and nothing that had failed was ever asked for again.</summary>
    public class WaitTests : NoSyncContext
    {
        [Test]
        public void TheWebsWaitTakesItsTimeAndEnds()
        {
            var watch = System.Diagnostics.Stopwatch.StartNew(); Wait.ByFrames(150).Sync(); Assert.That(watch.ElapsedMilliseconds, Is.InRange(140, 3000));
            watch.Restart(); Wait.ByFrames(0).Sync(); Assert.Less(watch.ElapsedMilliseconds, 1000);
        }

        [Test]
        public void ItIsCancelledAtOnce()
        {
            var stop = new CancellationTokenSource(); var wait = Wait.ByFrames(60000, stop.Token); stop.Cancel(); Assert.Catch<OperationCanceledException>(() => wait.Sync());
        }

        /// <summary>What needs a thread of .NET compiles, passes every test in the editor and does nothing on the web. The requests whose own timeout ends them keep their <c>CancelAfter</c> (it works on the desktop, where several pages share it).</summary>
        [Test]
        public void NobodyWaitsForAThreadTheWebDoesNotHave()
        {
            var bad = new Regex(@"Task\.Delay\(|CancelAfter\(|Task\.Run\(|ThreadPool\.|Thread\.Sleep\(|new Thread\(|new (System\.Threading\.)?Timer\(|ManualResetEvent|Parallel\.For|ConfigureAwait\(false\)");
            var ends = new HashSet<string> { "NvdbSource.cs", "NvdbSignals.cs", "NvdbSpeedCameras.cs", "Sr16Source.cs", "OsrmRouter.cs" }; var found = new List<string>();
            foreach (var f in Directory.GetFiles(Path.Combine(Application.dataPath, "_Rally/Runtime"), "*.cs", SearchOption.AllDirectories))
            {
                string name = Path.GetFileName(f); if (name == "Wait.cs") continue;
                foreach (var l in File.ReadLines(f)) if (!l.TrimStart().StartsWith("//") && bad.IsMatch(l) && !(ends.Contains(name) && l.Contains("cts.CancelAfter("))) found.Add(name + ": " + l.Trim());
            }
            Assert.IsEmpty(found, "use Rally.Core.Wait.For: " + string.Join(" | ", found));
        }

        /// <summary>The retries work now: five minutes without any service, twelve squares waiting for everything. They ask in turns with the services' pauses, not all the time, and nothing piles up.</summary>
        [Test]
        public void FiveMinutesWithoutAnyServiceStayPolite()
        {
            double now = 0; var waits = new List<(double at, TaskCompletionSource<bool> t)>(); var asked = new Dictionary<string, int>(); int most = 0;
            Task Delay(double ms, CancellationToken ct) { var t = new TaskCompletionSource<bool>(); waits.Add((now + ms, t)); most = Math.Max(most, waits.Count); return t.Task; }
            Task<T> Ask<T>(string what) where T : class { asked.TryGetValue(what, out int n); asked[what] = n + 1; return Task.FromResult<T>(null); }
            var fetch = new OverlayFetch
            {
                Breakers = new ServiceBreakers(null, () => now), Delay = Delay, Roads = (b, c) => Ask<RoadGraphData>("overpass"), Features = (b, c) => Ask<Features>("overpass"), Cover = (b, c) => Ask<CoverRaster>("nibio"), Surfaces = (b, c) => Ask<List<RoadSurfaceLine>>("nvdb"),
                Signs = (b, c) => Ask<SignSet>("nvdb"), Lights = (b, c) => Ask<LightSet>("nvdb"), Signals = (b, c) => Ask<SignalSet>("nvdb"),
            };
            for (int i = 0; i < 12; i++) _ = fetch.Fetch(new TileKey(TileKind.Coarse, 129 + i, 3251), new TileOverlay(), () => true, _ => { }, CancellationToken.None);
            while (waits.Count > 0 && now < 300000) { var next = waits.OrderBy(w => w.at).First(); waits.Remove(next); now = Math.Max(now, next.at); next.t.SetResult(true); }
            string said = string.Join(", ", asked.Select(a => $"{a.Key} {a.Value}")); Console.WriteLine("asked in 5 minutes: " + said + "; waiting at most " + most);
            foreach (var a in asked) Assert.LessOrEqual(a.Value, 12, $"questions to one service in 5 minutes: {said}"); Assert.LessOrEqual(most, 12 * 7, "one wait for each kind of each square");
        }
    }
}
