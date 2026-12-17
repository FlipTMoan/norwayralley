using System;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// The Geo tests use synchronous fakes, so every task is already complete; this just unwraps it. A task that is not done within
    /// <see cref="SyncTimeoutMs"/> fails the test instead of hanging the run: a live request (UnityWebRequest) completes on the main
    /// thread this blocks, so it never would (2026-12-17: a bundle without layer osms sent BundleTests to Overpass and the run hung).
    /// </summary>
    static class TestUtil
    {
        public const int SyncTimeoutMs = 60000;
        public static T Sync<T>(this Task<T> t) { Wait(t); return t.GetAwaiter().GetResult(); }
        public static void Sync(this Task t) { Wait(t); t.GetAwaiter().GetResult(); }

        static void Wait(Task t)
        {
            if (!t.IsCompleted && !((IAsyncResult)t).AsyncWaitHandle.WaitOne(SyncTimeoutMs))
                Assert.Fail($"task not done after {SyncTimeoutMs / 1000} s: it waits for the main thread (a live request?) that the test blocks");
        }
    }

    /// <summary>
    /// Unity installs a main-thread SynchronizationContext that only pumps between editor updates; a
    /// test that blocks on a task whose continuation was posted there would deadlock. Running the
    /// tests with no context makes continuations run inline, as they do on completion in the fakes.
    /// </summary>
    public abstract class NoSyncContext
    {
        SynchronizationContext saved;
        [SetUp] public void ClearContext() { saved = SynchronizationContext.Current; SynchronizationContext.SetSynchronizationContext(null); }
        [TearDown] public void RestoreContext() { SynchronizationContext.SetSynchronizationContext(saved); }
    }
}
