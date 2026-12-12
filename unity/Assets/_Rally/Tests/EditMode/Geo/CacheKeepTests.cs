using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Geo;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// Owner, 2026-12-11: "Make sure cached data stay put on local machine, and are not removed unless versioning requires it or
    /// user asks for it". No eviction (GeoCacheTests, CacheBudgetTests), a full store stops writing, the version sweep removes
    /// only old-version keys, CLEAR removes all or all but MY ROUTES.
    /// </summary>
    public class CacheKeepTests : NoSyncContext
    {
        static Task<byte[]> Bytes(int n) => Task.FromResult(new byte[n]);
        static List<string> Keys(MemoryBackend b) => b.ListByAge().Sync().Select(e => e.Key).OrderBy(k => k, StringComparer.Ordinal).ToList();

        [Test]
        public void AQuotaExceededWriteIsSkippedOnceAndTheGameKeepsPlayingFromTheNetwork()
        {
            var backend = new MemoryBackend { QuotaBytes = 2000 };
            var c = new GeoCache(backend);
            c.Fetch("a", () => Bytes(1000), "data").Sync();
            c.Fetch("b", () => Bytes(1000), "data").Sync();
            int tried = backend.PutsTried;
            byte[] v = null;
            Assert.DoesNotThrow(() => v = c.Fetch("c", () => Bytes(1000), "data").Sync(), "no crash");
            Assert.AreEqual(1000, v.Length, "the network's answer is used");
            Assert.IsTrue(c.Full);
            Assert.AreEqual(tried + 1, backend.PutsTried, "one refused write");
            for (int i = 0; i < 20; i++) c.Fetch("d" + i, () => Bytes(10), "data").Sync();
            Assert.AreEqual(tried + 1, backend.PutsTried, "no loop: a full store is not asked again");
            CollectionAssert.AreEqual(new[] { "a", "b" }, Keys(backend), "nothing was deleted to make room");
            int loads = 0;
            c.Fetch("a", () => { loads++; return Bytes(1); }, "data").Sync();
            Assert.AreEqual(0, loads, "stored entries still answer");
        }

        [Test]
        public void ARefusedWriteIsTriedAgainOnlyAfterARecheckFindsRoom()
        {
            double t = 0;
            var backend = new MemoryBackend { QuotaBytes = 1000 };
            var c = new GeoCache(backend, nowMs: () => t);
            c.Fetch("a", () => Bytes(1000), "dem").Sync();
            c.Fetch("b", () => Bytes(1000), "dem").Sync();
            Assert.IsTrue(c.Full);
            c.RefreshBudget().Sync();
            Assert.IsTrue(c.Full, "right after the refusal: still full");
            backend.QuotaBytes = -1;
            t += GeoCache.RecheckMs;
            c.RefreshBudget().Sync();
            Assert.IsFalse(c.Full, "minutes later with room: writing again");
            c.Fetch("b", () => Bytes(1000), "dem").Sync();
            CollectionAssert.AreEqual(new[] { "a", "b" }, Keys(backend));
        }

        [Test]
        public void TheVersionSweepRemovesOnlyOldVersionKeys()
        {
            const string data = "https://fliptmoan.github.io/norwayralley/data/";
            var stamps = new Dictionary<string, string> { { "roads", "new1" }, { "dem", "same" } };
            var backend = new MemoryBackend();
            var c = new GeoCache(backend);
            int v = OverpassQuery.RoadsVersion;
            var now = new DateTime(2026, 12, 11, 15, 20, 0, DateTimeKind.Utc);
            var put = new (string key, string kind)[]
            {
                ($"osmroads{v - 1}:59.1,10.1,59.2,10.2", "osmroads"),   // old roads version: gone
                ($"osmroads{v}:59.1,10.1,59.2,10.2", "osmroads"),       // current: stays
                ("overpass2:59.1,10.1,59.2,10.2", "osm"),              // still read as a fallback: stays
                ("overpass3:59.1,10.1,59.2,10.2", "osm"),
                ("overpass4:59.1,10.1,59.2,10.2", "osm"),
                ("overpass:59.10000,10.10000,59.20000,10.20000", "osm"), // the JS game's key: stays
                (data + "roads/1_2.gtnd?v=old0", "bundle"),             // re-baked folder: gone
                (data + "roads/1_2.gtnd?v=new1", "bundle"),
                (data + "dem/1_2.gtdm?v=same", "bundle"),               // unchanged folder: stays
                (data + "far/0_0.gtdm?v=x", "bundle"),                  // no stamp in this manifest: compared with built (b1): gone
                ("http://localhost:8000/data/roads/1_2.gtnd?v=old0", "bundle"),   // another bundle: not judged
                ("https://api.met.no/x?lat=59&lon=10#2026-12-11T15", "weather"),   // this hour: stays
                ("https://api.met.no/x?lat=59&lon=10#2026-12-11T14", "weather"),   // the last hour: stays
                ("https://api.met.no/x?lat=59&lon=10#2026-12-10T09", "weather"),   // past: gone
                ("https://ws.geonorge.no/dem?bbox=1,2,3,4", "dem"),
            };
            foreach (var (key, kind) in put) c.Fetch(key, () => Bytes(10), kind).Sync();
            c.Pin(data + "roads/1_2.gtnd?v=old0", "route1").Sync();
            Func<string, bool> rule = k => BundleSource.IsStale(k, data, stamps, "b1");
            var r = c.Sweep(e => CacheVersions.Obsolete(e, now) || (e.Kind == "bundle" && rule(e.Key)), "test").Sync();
            Assert.AreEqual(4, r.Entries);
            CollectionAssert.AreEquivalent(new[] { "route1" }, r.Pins, "the route that pinned an old cell is told");
            var left = Keys(backend);
            Assert.IsFalse(left.Contains($"osmroads{v - 1}:59.1,10.1,59.2,10.2"));
            Assert.IsFalse(left.Contains(data + "roads/1_2.gtnd?v=old0"));
            Assert.IsFalse(left.Contains(data + "far/0_0.gtdm?v=x"));
            Assert.IsFalse(left.Contains("https://api.met.no/x?lat=59&lon=10#2026-12-10T09"));
            Assert.AreEqual(put.Length - 4, left.Count, "everything else stays");
        }

        [Test]
        public void ClearRemovesEverythingAndClearKeepMyRoutesKeepsThePinnedEntries()
        {
            var backend = new MemoryBackend();
            var c = new GeoCache(backend);
            foreach (var k in new[] { "a", "b", "route-tile", "route-line" }) c.Fetch(k, () => Bytes(100), "data").Sync();
            c.Pin("route-tile", "r1").Sync();
            c.Pin("route-line", "r1").Sync();
            Assert.AreEqual(2, c.ClearUnpinned().Sync());
            CollectionAssert.AreEqual(new[] { "route-line", "route-tile" }, Keys(backend));
            Assert.AreEqual(200, c.Stats().Sync().PinnedBytes);
            c.Clear().Sync();
            Assert.AreEqual(0, c.Stats().Sync().Entries, "CLEAR ALL: nothing left, MY ROUTES' downloads too");
        }

        [Test]
        public void ASweepOfManyEntriesDeletesInBatchesWithAPauseBetween()
        {
            var backend = new MemoryBackend();
            var c = new GeoCache(backend);
            for (int i = 0; i < GeoCache.DeleteBatch * 2 + 5; i++) c.Fetch("osmroads1:" + i, () => Bytes(1), "osmroads").Sync();
            int pauses = 0;
            var r = c.Sweep(e => true, "test", () => { pauses++; return Task.CompletedTask; }).Sync();
            Assert.AreEqual(GeoCache.DeleteBatch * 2 + 5, r.Entries);
            Assert.AreEqual(2, pauses);
            Assert.AreEqual(0, backend.ListByAge().Sync().Count);
        }
    }
}
