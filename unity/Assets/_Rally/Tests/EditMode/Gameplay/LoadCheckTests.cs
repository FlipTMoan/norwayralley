using System.Collections.Generic;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using Rally.Gameplay;
using Rally.Tests.Geo;
using Rally.World;

namespace Rally.Tests.Gameplay
{
    /// <summary>The load check (2026-12-02): what did not load per data type, and RETRY asking every waiting lane again now.</summary>
    public class LoadCheckTests : NoSyncContext
    {
        static readonly TileKey Key = new TileKey(TileKind.Coarse, 3, 3290);

        [Test]
        public void RetryAsksAWaitingLaneAgainAtOnceAndLiftsThePause()
        {
            int signs = 0; double now = 0;
            var waits = new List<TaskCompletionSource<bool>>();
            var f = new OverlayFetch
            {
                Breakers = new ServiceBreakers(null, () => now),
                Roads = (b, ct) => Task.FromResult(new RoadGraphData()),
                Features = (b, ct) => Task.FromResult(new Features()),
                Cover = (b, ct) => Task.FromResult(new CoverRaster(4, 4, b)),
                Signs = (b, ct) => { signs++; return Task.FromResult(signs >= 2 ? new SignSet() : null); },   // NVDB answers the second time
            };
            f.Delay = (ms, ct) => { var t = new TaskCompletionSource<bool>(); ct.Register(() => t.TrySetCanceled()); waits.Add(t); return t.Task; };
            var d = new TileOverlay();
            var all = f.Fetch(Key, d, () => true, _ => { }, default);
            Assert.IsNull(d.Signs); Assert.IsTrue(f.Breakers.Nvdb.IsOpen, "NVDB paused after no answer");
            f.RetryNow();
            Assert.AreEqual(2, signs, "asked again now, not after the pause");
            Assert.IsNotNull(d.Signs);
            Assert.IsTrue(all.IsCompleted, "every lane has its answer");
        }

        [Test]
        public void RowsNameWhatIsMissingAndTheDroppedSigns()
        {
            var f = new OverlayFetch { Signs = (b, ct) => null, Lights = null, Signals = null, Surfaces = null };
            var full = new TileOverlay { Roads = new RoadGraphData(), Features = new Features(), Cover = new CoverRaster(4, 4, Key.Bounds), Signs = new SignSet(), SignsDone = true, SignsPlaced = 40, SignsOffRoad = 3 };
            var noSigns = new TileOverlay { Roads = new RoadGraphData(), Features = new Features(), Cover = new CoverRaster(4, 4, Key.Bounds) };
            var rows = LoadCheck.Rows(4, 4, new[] { full, noSigns }, f);
            var byName = new Dictionary<string, LoadCheck.Row>(); foreach (var r in rows) byName[r.Name] = r;
            Assert.IsFalse(byName.ContainsKey("NVDB street lights"), "no source, no row");
            Assert.IsTrue(byName["Terrain"].Complete && byName["OSM roads"].Complete && byName["Forest"].Complete);
            Assert.AreEqual((1, 2), (byName["NVDB signs"].Done, byName["NVDB signs"].Total));
            Assert.IsFalse(byName["NVDB signs"].Complete);
            StringAssert.Contains("40 drawn, 3 with no drawn road", byName["Signs placed"].Note);
            Assert.IsTrue(LoadCheck.AnyMissing(rows));
            noSigns.Signs = new SignSet(); noSigns.SignsDone = true;
            Assert.IsFalse(LoadCheck.AnyMissing(LoadCheck.Rows(4, 4, new[] { full, noSigns }, f)), "all in (the dropped plates are a warning, not a gap)");
        }
    }
}
