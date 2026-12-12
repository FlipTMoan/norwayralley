using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using Rally.Tests.Geo;
using Rally.World;
using Unity.Mathematics;

namespace Rally.Tests.Gameplay
{
    /// <summary>
    /// MY ROUTES and a route's download kept locally (plan_20261122 Parts 1 and 2): the saved list in localStorage, cache
    /// pins that LRU eviction skips, the route's tile list at both detail levels, the paced download and a drive from the
    /// cache with the network off.
    /// </summary>
    public class SavedRoutesTests : NoSyncContext
    {
        static readonly LatLon A = new LatLon(61.11500, 10.46600), B = new LatLon(60.53400, 8.20600);   // Lillehammer, Geilo

        sealed class Storage
        {
            public readonly Dictionary<string, string> Map = new Dictionary<string, string>();
            public string Get(string k) => Map.TryGetValue(k, out var v) ? v : null;
            public void Set(string k, string v) => Map[k] = v;
        }

        // ---- the list ----

        [Test]
        public void ARouteIsSavedOnceRenamedDeletedAndTheListSurvivesAReload()
        {
            var store = new Storage();
            var list = new SavedRouteList(store.Get, store.Set);
            var t = new DateTime(2026, 11, 22, 10, 0, 0, DateTimeKind.Utc);
            var r = list.Add("Lillehammer → Geilo", A, B, "driving", 12345, t);
            Assert.AreSame(r, list.Add("again", A, B, "driving", 12345, t.AddMinutes(1)), "the same picks and profile are not saved twice");
            var other = list.Add("Geilo → Lillehammer", B, A, "driving", 12000, t.AddMinutes(2));
            Assert.AreEqual(2, list.Routes.Count);
            Assert.AreSame(other, list.Routes[0], "newest first");

            Assert.IsTrue(list.Rename(r.Id, "  " + new string('x', 80) + "  "));
            Assert.AreEqual(SavedRouteList.MaxName, r.Name.Length, "names are cut to 60 characters");
            Assert.IsFalse(list.Rename(r.Id, "   "), "an empty name keeps the old one");
            list.Rename(r.Id, "Over the fjell");
            r.Status = "done"; r.FineDone = r.FineTotal = 412; r.CoarseDone = r.CoarseTotal = 38; r.Bytes = 38L << 20;
            list.Save();

            var reloaded = new SavedRouteList(store.Get, store.Set);   // the page reloaded
            Assert.AreEqual(2, reloaded.Routes.Count);
            var back = reloaded.Get(r.Id);
            Assert.AreEqual("Over the fjell", back.Name);
            Assert.AreEqual(A.Lat, back.A.Lat, 1e-9); Assert.AreEqual(B.Lon, back.B.Lon, 1e-9);
            Assert.AreEqual(12.345, back.LengthM / 1000, 1e-6);
            StringAssert.Contains("cached 100 %, 38 MB · fine 412/412 · coarse 38/38", back.Info());
            Assert.AreSame(back, reloaded.Find(new LatLon(A.Lat + 4e-6, A.Lon), B, "driving"), "found by its share-link picks");
            Assert.IsNull(reloaded.Find(A, B, "cycling"));

            Assert.IsTrue(reloaded.Delete(other.Id));
            Assert.AreEqual(1, new SavedRouteList(store.Get, store.Set).Routes.Count);
        }

        [Test]
        public void AnUnreadableListStartsEmpty()
        {
            var store = new Storage();
            store.Set(SavedRouteList.StorageKey, "{not json");
            Assert.AreEqual(0, new SavedRouteList(store.Get, store.Set).Routes.Count);
        }

        [Test]
        public void Polyline6RoundTripsWithinAMicrodegree()
        {
            var pts = new List<LatLon> { A, new LatLon(61.0, 10.0), new LatLon(-33.9, 151.2), B };
            var text = Polyline.Encode(pts);
            var back = Polyline.Decode(text);
            Assert.AreEqual(pts.Count, back.Count);
            for (int i = 0; i < pts.Count; i++) { Assert.AreEqual(pts[i].Lat, back[i].Lat, 1e-6); Assert.AreEqual(pts[i].Lon, back[i].Lon, 1e-6); }
            Assert.AreEqual("_izlhA~rlgdF", Polyline.Encode(new[] { new LatLon(38.5, -120.2) }), "Google's first example point at 1e-6");
            Assert.IsNull(Polyline.Decode("_"), "a cut polyline is not read");
        }

        // ---- pins ----

        [Test]
        public void PinsCountASharedTileOnceNothingIsEvictedAndUnpinningDeletesNothing()
        {
            double t = 0;
            var mem = new MemoryBackend();
            var c = new GeoCache(mem, budget: 3500, nowMs: () => t += 61000);
            bool Has(string key) => mem.ListByAge().Sync().Any(e => e.Key == key);   // looks at the store, not through the cache
            c.Fetch("shared", () => Task.FromResult(new byte[1000]), "data").Sync();
            c.Fetch("old", () => Task.FromResult(new byte[1000]), "data").Sync();
            Assert.IsTrue(c.Pin("shared", "r1").Sync());
            Assert.IsTrue(c.Pin("shared", "r2").Sync());
            Assert.IsFalse(c.Pin("missing", "r1").Sync(), "only stored entries are pinned");
            var st = c.Stats().Sync();
            Assert.AreEqual(2000, st.Bytes, "a tile two routes share is counted once");
            Assert.AreEqual(1000, st.PinnedBytes);

            c.Fetch("a", () => Task.FromResult(new byte[1000]), "data").Sync();
            c.Fetch("b", () => Task.FromResult(new byte[1000]), "data").Sync();   // 4000 > 3500: b is not stored, nothing goes
            Assert.IsTrue(Has("shared") && Has("old") && Has("a"), "nothing is evicted (owner 2026-12-11)");
            Assert.IsFalse(Has("b"), "past the write limit a new answer is used, not stored");

            c.Unpin("r1").Sync();
            Assert.AreEqual(1000, c.Stats().Sync().PinnedBytes, "still pinned by r2");
            c.Unpin("r2").Sync();
            Assert.AreEqual(0, c.Stats().Sync().PinnedBytes);
            Assert.IsTrue(Has("shared"), "unpinning deletes nothing");
            c.ClearUnpinned().Sync();
            Assert.IsFalse(Has("shared"), "now a plain entry: CLEAR KEEP MY ROUTES removes it");
        }

        [Test]
        public void TheFileStoreKeepsPinsAcrossRewritesAndReadsOldMetaFiles()
        {
            var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "rally-pins-" + Guid.NewGuid().ToString("N"));
            try
            {
                var fb = new FileBackend(dir);
                fb.Put(new CacheEntry { Key = "k", Kind = "dem", Value = new byte[10], Size = 10, At = 1 }).Sync();
                Assert.IsTrue(fb.AddPin("k", "r1").Sync());
                fb.Put(new CacheEntry { Key = "k", Kind = "dem", Value = new byte[10], Size = 10, At = 99 }).Sync();   // an LRU touch
                Assert.AreEqual("r1", fb.ListByAge().Sync().Single().Pins, "a rewrite keeps the pins");
                var meta = System.IO.Directory.GetFiles(dir, "*.meta").Single();
                System.IO.File.WriteAllLines(meta, System.IO.File.ReadAllLines(meta).Take(5));   // a meta file from before 2026-11-22
                Assert.IsFalse(fb.ListByAge().Sync().Single().Pinned);
                Assert.IsNotNull(fb.Get("k").Sync());
                fb.AddPin("k", "r2").Sync();
                fb.RemovePin("r2").Sync();
                Assert.IsFalse(fb.ListByAge().Sync().Single().Pinned);
            }
            finally { if (System.IO.Directory.Exists(dir)) System.IO.Directory.Delete(dir, true); }
        }

        // ---- the route's tiles ----

        /// <summary>A winding 12 km line (UTM 33) through the hills east of Sauda.</summary>
        static List<Utm33> Line()
        {
            var pts = new List<Utm33>();
            for (int i = 0; i <= 240; i++) { double s = i * 50; pts.Add(new Utm33(-30000 + s, 6620000 + 900 * Math.Sin(s / 1500) + 0.00002 * s * s)); }
            return pts;
        }

        [Test]
        public void TheTileListHasEveryFineTileWithin300mOfTheLineAndNoDuplicates()
        {
            var line = Line();
            var tiles = RouteTiles.Along(line);
            var fine = new HashSet<TileKey>(tiles.Fine);
            Assert.AreEqual(tiles.Fine.Count, fine.Count, "fine keys once");
            Assert.AreEqual(tiles.Coarse.Count, tiles.Coarse.Distinct().Count(), "coarse keys once");
            Assert.IsTrue(tiles.Fine.All(k => k.Kind == TileKind.Fine) && tiles.Coarse.All(k => k.Kind == TileKind.Coarse));
            // Every ground point within RouteFineBand of the line, along the whole line, lies in a listed 1 m tile.
            int checkedPoints = 0;
            for (int i = 1; i < line.Count; i++)
                for (double f = 0; f < 1; f += 0.1)
                {
                    var d = line[i].Minus(line[i - 1]);
                    var p = line[i - 1] + d * f;
                    var n = math.normalize(new double2(-d.y, d.x));
                    for (double off = -TileScheduler.RouteFineBand; off <= TileScheduler.RouteFineBand; off += 10)
                    {
                        var q = p + n * off;
                        Assert.IsTrue(fine.Contains(TileKey.At(TileKind.Fine, q)), $"no fine tile at {q}, {off} m beside the line");
                        checkedPoints++;
                    }
                }
            Assert.Greater(checkedPoints, 40000);
            Assert.Less(tiles.Fine.Count, 12000 / 256 * 9, "a band along the line, not a box around start and finish");
        }

        [Test]
        public void TheTileListCoversEveryTileTheSchedulerLoadsAlongTheStage()
        {
            var line = Line();
            var tiles = RouteTiles.Along(line);
            var listed = new HashSet<TileKey>(tiles.Coarse.Concat(tiles.Fine));
            var wanted = SchedulerAlong(line);
            var missing = wanted.Where(k => !listed.Contains(k)).ToList();
            Assert.IsEmpty(missing, $"{missing.Count} of {wanted.Count} tiles the stage loads are not in the download, e.g. {missing.FirstOrDefault()}");
            Assert.Greater(wanted.Count(k => k.Kind == TileKind.Fine), 100);
        }

        /// <summary>Every tile a real scheduler creates while a car drives the line at 108 km/h (roads = the line near the car).</summary>
        static HashSet<TileKey> SchedulerAlong(List<Utm33> line)
        {
            var sched = new TileScheduler();
            var seen = new HashSet<TileKey>();
            sched.Created += k => seen.Add(k);
            var near = new List<Utm33>();
            for (int i = 0; i + 1 < line.Count; i++)
            {
                var v = math.normalize(line[i + 1].Minus(line[i])) * 30;
                near.Clear();
                foreach (var p in line) if (math.length(p.Minus(line[i])) < 600) near.Add(p);
                sched.Update(line[i], v, near);
                while (sched.TryDequeue(out var k)) sched.MarkReady(k);
            }
            return seen;
        }

        // ---- the download ----

        /// <summary>A stand-in for the services: answers per key unless offline, counts the asks; sources over any cache view.</summary>
        sealed class FakeNet
        {
            public bool Offline;
            public int Asks;
            /// <summary>Every key that went to the network, in order.</summary>
            public readonly List<string> Asked = new List<string>();
            public readonly List<TaskCompletionSource<byte[]>> Held = new List<TaskCompletionSource<byte[]>>();
            public bool Hold;

            Task<byte[]> Ask(string key)
            {
                Asks++; Asked.Add(key);
                if (Offline) return Task.FromResult<byte[]>(null);
                if (!Hold) return Task.FromResult(new byte[100]);
                var t = new TaskCompletionSource<byte[]>();
                Held.Add(t);
                return t.Task;
            }

            static string B(Bounds25833 b) => FormattableString.Invariant($"{b.MinE:0},{b.MinN:0},{b.MaxE:0},{b.MaxN:0}");

            async Task<T> Get<T>(IGeoCache c, string key, Func<T> make) where T : class
                => await c.Fetch(key, () => Ask(key), "fake-" + key.Substring(0, key.IndexOf(':'))) == null ? null : make();   // placeholder bytes: not a real DTM or PNG (GeoCache.Intact)

            public PrefetchSources Make(IGeoCache c) => new PrefetchSources
            {
                Dem = async (k, ct) => await Get(c, $"dem:{k.CellM}:{B(k.Bounds)}", () => new object()) != null,
                Roads = (b, ct) => Get(c, "osm:" + B(b), () => new RoadGraphData()),
                Features = (b, ct) => Get(c, "osm:" + B(b), () => new Features()),
                Cover = (b, ct) => Get(c, "sr16:" + B(b), () => new CoverRaster(4, 4, b)),
                Surfaces = (b, ct) => Get(c, "nvdb-s:" + B(b), () => new List<RoadSurfaceLine>()),
                Signs = (b, ct) => Get(c, "nvdb-t:" + B(b), () => new SignSet()),
                Lights = (b, ct) => Get(c, "nvdb-l:" + B(b), () => new LightSet()),
                Signals = (b, ct) => Get(c, "nvdb-g:" + B(b), () => new SignalSet()),
                SpeedCameras = async (b, ct) => await Get(c, "nvdb-c:" + B(b), () => new object()) != null,
            };
        }

        static RoutePrefetch Prefetch(FakeNet net, ServiceBreakers breakers = null)
        {
            breakers ??= new ServiceBreakers();
            return new RoutePrefetch { Make = net.Make, Breakers = () => breakers, Delay = (ms, ct) => Task.CompletedTask };
        }

        static RouteTiles ShortTiles() => RouteTiles.Along(Line().Take(41).ToList());   // 2 km

        /// <summary>2026-12-02 "cache all fetched data for a route; when incomplete fetch only the missing data".</summary>
        [Test]
        public void APartialDownloadFetchesOnlyItsMissingDataAgainAndTheListRemembersWhatIsMissing()
        {
            var net = new FakeNet();
            var tiles = ShortTiles();
            var bad = tiles.Coarse[0].Bounds;
            bool signsDown = true;
            double clock = 0;
            var p = Prefetch(net, new ServiceBreakers(null, () => clock));
            p.Delay = (ms, ct) => { clock += ms; return Task.CompletedTask; };
            p.Make = c =>
            {
                var s = net.Make(c);
                var signs = s.Signs;
                s.Signs = (b, ct) => signsDown && b.MinE == bad.MinE && b.MinN == bad.MinN ? Task.FromResult<SignSet>(null) : signs(b, ct);
                return s;
            };
            var cache = new GeoCache(new MemoryBackend());
            var r = new SavedRoute { Id = "r1", Name = "test" };
            p.Run(r, tiles, cache, null, CancellationToken.None).Sync();
            Assert.AreEqual("partial", r.Status);
            CollectionAssert.AreEqual(new[] { SavedRoute.TileName(tiles.Coarse[0]) }, r.Missing, "only the tile whose signs failed is missing");
            Assert.AreEqual(tiles.Coarse.Count - 1, r.CoarseDone); Assert.AreEqual(tiles.Fine.Count, r.FineDone);
            var keys = cache.Stats().Sync().Entries;
            Assert.Greater(keys, 0);

            var store = new Storage(); var list = new SavedRouteList(store.Get, store.Set);
            var saved = list.Add("test", new LatLon(60, 10), new LatLon(60.1, 10.1), "driving", 2000, DateTime.UtcNow);
            saved.Missing.AddRange(r.Missing); saved.Status = "partial"; list.Save();
            CollectionAssert.AreEqual(r.Missing, new SavedRouteList(store.Get, store.Set).Get(saved.Id).Missing, "the missing tiles survive a reload");

            signsDown = false;
            var cachedBefore = new HashSet<string>(net.Asked.Where(k => cache.Contains(k).Sync()));   // what the first run got into the cache
            int askedBefore = net.Asked.Count;
            p.Run(r, tiles, cache, null, CancellationToken.None).Sync();
            Assert.AreEqual("done", r.Status);
            Assert.IsEmpty(r.Missing);
            Assert.AreEqual((tiles.Coarse.Count, tiles.Fine.Count), (r.CoarseDone, r.FineDone));
            var again = net.Asked.Skip(askedBefore).ToList();
            string badBox = FormattableString.Invariant($"{bad.MinE:0},{bad.MinN:0},{bad.MaxE:0},{bad.MaxN:0}");
            CollectionAssert.Contains(again, "nvdb-t:" + badBox, "the failed signs were asked for again");
            foreach (var k in again)
            {
                Assert.IsFalse(cachedBefore.Contains(k), $"{k} was cached already and went to the network again");
                StringAssert.EndsWith(badBox, k, "only the missing tile's data is asked for");
            }
        }

        [Test]
        public void TheDownloadKeepsTrafficLightsAndSpeedCamerasToo()
        {
            var net = new FakeNet();
            var c = new GeoCache(new MemoryBackend());
            var r = new SavedRoute { Id = "r1" };
            var tiles = ShortTiles();
            Prefetch(net).Run(r, tiles, c, null, CancellationToken.None).Sync();
            Assert.AreEqual("done", r.Status);
            Assert.AreEqual(tiles.Coarse.Count, c.CountsOf("fake-nvdb-g").fetched, "traffic lights of every coarse tile");
            Assert.AreEqual(tiles.Coarse.Count, c.CountsOf("fake-nvdb-c").fetched, "speed cameras of every coarse tile");
        }

        [Test]
        public void TheDownloadPinsEveryTileAndCountsBothLevels()
        {
            var net = new FakeNet();
            var c = new GeoCache(new MemoryBackend());
            var r = new SavedRoute { Id = "r1", Name = "test" };
            var tiles = ShortTiles();
            Prefetch(net).Run(r, tiles, c, null, CancellationToken.None).Sync();
            Assert.AreEqual("done", r.Status);
            Assert.AreEqual(tiles.Fine.Count, r.FineDone); Assert.AreEqual(tiles.Fine.Count, r.FineTotal);
            Assert.AreEqual(tiles.Coarse.Count, r.CoarseDone); Assert.AreEqual(tiles.Coarse.Count, r.CoarseTotal);
            StringAssert.Contains($"fine {tiles.Fine.Count}/{tiles.Fine.Count} · coarse {tiles.Coarse.Count}/{tiles.Coarse.Count}", r.Info());
            var st = c.Stats().Sync();
            Assert.AreEqual(st.Bytes, st.PinnedBytes, "every entry the download stored is pinned");
            Assert.AreEqual(st.Entries * 100, r.Bytes, "each entry counted once");
        }

        [Test]
        public void ADownloadWhileTheCacheIsFullSaysNotStoredInsteadOfDone()
        {
            // Coordinator 2026-12-11: a route fetched while the cache is full must not claim it drives offline.
            var net = new FakeNet();
            var c = new GeoCache(new MemoryBackend(), budget: 250);   // room for two of the 100-byte answers, then full
            var r = new SavedRoute { Id = "r1", Name = "full" };
            Prefetch(net).Run(r, ShortTiles(), c, null, CancellationToken.None).Sync();
            Assert.IsTrue(c.Full);
            Assert.AreEqual("notstored", r.Status);
            Assert.IsFalse(r.Downloaded);
            StringAssert.Contains("NOT STORED: CACHE FULL", r.Info());
            // With room again (a larger limit stands in for CLEAR), the same download is kept and the row says done.
            c.SetBudget(GeoCache.MaxBudget).Sync();
            c.RefreshBudget().Sync();
            Assert.IsFalse(c.Full);
            Prefetch(net).Run(r, ShortTiles(), c, null, CancellationToken.None).Sync();
            Assert.AreEqual("done", r.Status);
        }

        /// <summary>The corridor's road regions are asked for before any DTM, map feature or other tile data (plan_20261122_road_regions).</summary>
        [Test]
        public void TheDownloadAsksForTheRoadRegionsFirst()
        {
            var net = new FakeNet();
            var order = new List<string>();
            var p = Prefetch(net);
            p.Make = c =>
            {
                var s = net.Make(c);
                var dem = s.Dem; var features = s.Features;
                s.Dem = (k, ct) => { order.Add("dem"); return dem(k, ct); };
                s.Features = (b, ct) => { order.Add("features"); return features(b, ct); };
                s.RoadRegion = (r, ct) => { order.Add("region"); return Task.FromResult(true); };
                s.Roads = (b, ct) => { order.Add("tile roads asked"); return Task.FromResult(new RoadGraphData()); };
                return s;
            };
            var r = new SavedRoute { Id = "r1" };
            var tiles = ShortTiles();
            p.Run(r, tiles, new GeoCache(new MemoryBackend()), null, CancellationToken.None).Sync();
            Assert.AreEqual("done", r.Status);
            int regions = order.Count(o => o == "region");
            var expected = tiles.Coarse.SelectMany(RoadRegions.Around).Distinct().Count();
            Assert.AreEqual(expected, regions, "each region of the corridor (and its tiles' neighbours) once");
            Assert.IsTrue(order.Take(regions).All(o => o == "region"), "the regions come before anything else");
            CollectionAssert.DoesNotContain(order, "tile roads asked", "a tile's roads come from its regions, not a query of its own");
        }

        [Test]
        public void TheDownloadKeepsAtMostTwoRequestsInFlightAndWaitsWhileDrivingIsBusy()
        {
            var net = new FakeNet { Hold = true };
            var c = new GeoCache(new MemoryBackend());
            bool busy = true; int waits = 0;
            var p = Prefetch(net);
            p.Busy = () => busy;
            p.Delay = (ms, ct) => { waits++; if (waits > 3) busy = false; return Task.CompletedTask; };
            var r = new SavedRoute { Id = "r1" };
            var run = p.Run(r, ShortTiles(), c, null, CancellationToken.None);
            Assert.Greater(waits, 0, "the first request waited for the driving world");
            for (int guard = 0; guard < 100000 && !run.IsCompleted; guard++)
            {
                Assert.LessOrEqual(net.Held.Count(t => !t.Task.IsCompleted), 2, "at most two requests at a time");
                var next = net.Held.FirstOrDefault(t => !t.Task.IsCompleted);
                if (next == null) break;
                next.SetResult(new byte[100]);
            }
            Assert.IsTrue(run.IsCompleted);
            Assert.AreEqual(2, p.MostInFlight);
            Assert.AreEqual("done", r.Status);
        }

        [Test]
        public void APausedServiceHoldsBackOnlyItsOwnDataAndAFailingTileMakesThePartPartial()
        {
            double now = 0;
            var breakers = new ServiceBreakers(null, () => now);
            breakers.Nvdb.Trip();   // NVDB paused when the download starts
            var net = new FakeNet();
            var p = Prefetch(net, breakers);
            int nvdbAsksWhilePaused = 0;
            var make = p.Make;
            p.Make = c => { var s = make(c); var signs = s.Signs; s.Signs = (b, ct) => { if (breakers.Nvdb.IsOpen) nvdbAsksWhilePaused++; return signs(b, ct); }; return s; };
            p.Delay = (ms, ct) => { now += ms; return Task.CompletedTask; };   // the pause runs out while the lanes wait
            var r = new SavedRoute { Id = "r1" };
            p.Run(r, ShortTiles(), new GeoCache(new MemoryBackend()), null, CancellationToken.None).Sync();
            Assert.AreEqual(0, nvdbAsksWhilePaused, "NVDB was not asked during its pause");
            Assert.AreEqual("done", r.Status, "and was asked after it");

            var offline = new FakeNet { Offline = true };
            var r2 = new SavedRoute { Id = "r2" };
            double clock = 0;
            var p2 = Prefetch(offline, new ServiceBreakers(null, () => clock));
            p2.Delay = (ms, ct) => { clock += ms; return Task.CompletedTask; };   // each pause runs out while waited for
            p2.Run(r2, ShortTiles(), new GeoCache(new MemoryBackend()), null, CancellationToken.None).Sync();
            Assert.AreEqual("partial", r2.Status, "no answers: the download ends partial instead of asking forever");
            Assert.AreEqual(0, r2.FineDone + r2.CoarseDone);
        }

        [Test]
        public void AStoppedDownloadFreesItsSlotsAtOnceEvenWhileItsLoadsHang()
        {
            var net = new FakeNet { Hold = true };
            var p = Prefetch(net);
            var stop = new CancellationTokenSource();
            var first = p.Run(new SavedRoute { Id = "r1" }, ShortTiles(), new GeoCache(new MemoryBackend()), null, stop.Token);
            Assert.AreEqual(2, net.Held.Count, "two loads in flight, both hanging");
            stop.Cancel();   // the route was deleted
            Assert.IsTrue(first.IsCompleted, "the stopped download ends without waiting for them");
            var r2 = new SavedRoute { Id = "r2" };
            var second = p.Run(r2, ShortTiles(), new GeoCache(new MemoryBackend()), null, CancellationToken.None);
            Assert.AreEqual(4, net.Held.Count, "the next download gets both slots");
            for (int guard = 0; guard < 100000 && !second.IsCompleted; guard++)
            {
                var next = net.Held.FirstOrDefault(t => !t.Task.IsCompleted);
                if (next == null) break;
                next.SetResult(new byte[100]);
            }
            Assert.AreEqual("done", r2.Status);
        }

        [Test]
        public void AnOverpassThatNeverAnswersHoldsBackOnlyTheCoarseTiles()
        {
            double clock = 0;
            var net = new FakeNet();
            var p = Prefetch(net, new ServiceBreakers(null, () => clock));
            p.Delay = (ms, ct) => { clock += ms; return Task.CompletedTask; };
            var make = p.Make;
            p.Make = c => { var s = make(c); s.Roads = (b, ct) => Task.FromResult<RoadGraphData>(null); return s; };
            var r = new SavedRoute { Id = "r1" };
            var tiles = ShortTiles();
            p.Run(r, tiles, new GeoCache(new MemoryBackend()), null, CancellationToken.None).Sync();
            Assert.AreEqual(tiles.Fine.Count, r.FineDone, "every 1 m tile along the road is in");
            Assert.AreEqual(0, r.CoarseDone);
            Assert.AreEqual("partial", r.Status);
        }

        [Test]
        public void ASavedRouteDrivesWithTheNetworkOffFromItsPinnedCache()
        {
            var net = new FakeNet();
            double t = 0;
            var cache = new GeoCache(new MemoryBackend(), nowMs: () => t += 61000);
            var store = new Storage();
            var list = new SavedRouteList(store.Get, store.Set);
            var line = Line();
            var lineLatLon = line.Select(Proj.ToLatLon).ToList();
            var r = list.Add("Sauda hills", lineLatLon[0], lineLatLon[lineLatLon.Count - 1], "driving", 12000, DateTime.UtcNow);
            string key = SavedRouteList.GeometryKey(r.Id);
            cache.Fetch(key, () => Task.FromResult(Encoding.UTF8.GetBytes(Polyline.Encode(lineLatLon))), "route").Sync();
            cache.Pin(key, r.Id).Sync();
            var tiles = RouteTiles.Along(line);
            Prefetch(net).Run(r, tiles, cache, null, CancellationToken.None).Sync();
            Assert.AreEqual("done", r.Status);

            // Later driving elsewhere reaches the write limit: writing stops, the route's data stays (nothing is evicted).
            long kept = cache.Stats().Sync().Bytes;
            cache.SetBudget(kept + 5000).Sync();
            for (int i = 0; i < 300; i++) cache.Fetch("elsewhere:" + i, () => Task.FromResult(new byte[100]), "data").Sync();
            Assert.LessOrEqual(cache.Stats().Sync().Bytes, kept + 5000);

            // The network goes off; the page reloads (list from localStorage) and the stage loads.
            net.Offline = true;
            int asks = net.Asks;
            var saved = new SavedRouteList(store.Get, store.Set).Find(r.A, r.B, "driving");
            Assert.IsNotNull(saved);
            var bytes = cache.Fetch(SavedRouteList.GeometryKey(saved.Id), () => Task.FromResult<byte[]>(null), "route").Sync();
            var stageLine = Polyline.Decode(Encoding.UTF8.GetString(bytes)).Select(Proj.ToUtm).ToList();
            Assert.AreEqual(line.Count, stageLine.Count, "the stage line comes from the saved route, no router");
            var src = net.Make(cache);
            int coarse = 0, fine = 0;
            foreach (var k in SchedulerAlong(stageLine))
            {
                Assert.IsTrue(src.Dem(k, CancellationToken.None).Sync(), $"DTM of {k} from the cache");
                if (k.Kind == TileKind.Fine) { fine++; continue; }
                coarse++;
                Assert.IsNotNull(src.Roads(k.Bounds, CancellationToken.None).Sync(), $"roads of {k}");
                Assert.IsNotNull(src.Cover(k.Bounds, CancellationToken.None).Sync(), $"forest of {k}");
                Assert.IsNotNull(src.Surfaces(k.Bounds, CancellationToken.None).Sync());
                Assert.IsNotNull(src.Signs(k.Bounds, CancellationToken.None).Sync());
                Assert.IsNotNull(src.Lights(k.Bounds, CancellationToken.None).Sync());
            }
            Assert.AreEqual(asks, net.Asks, "nothing was asked of the network");
            Assert.Greater(fine, 100); Assert.Greater(coarse, 10);
        }

        [Test]
        public void ASavedRouteIsFoundTheOtherWayForAReversedDrive()
        {
            var store = new Storage();
            var list = new SavedRouteList(store.Get, store.Set);
            var r = list.Add("Lillehammer → Geilo", A, B, "driving", 12345, new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc));

            Assert.AreSame(r, list.FindEitherWay(A, B, "driving", out bool reversed)); Assert.IsFalse(reversed, "saved this way");
            // ⇄ on the row: the link's ends are swapped, so the stage asks for B → A and drives the saved line backwards.
            var l = ShareLinks.Parse(ShareLinks.Osrm(r.A, r.B, r.Profile, reverse: true)).Value;
            Assert.AreSame(r, list.FindEitherWay(l.A, l.B, l.Profile, out reversed)); Assert.IsTrue(reversed, "found the other way");
            Assert.IsNull(list.Find(l.A, l.B, l.Profile), "a plain Find stays one-way (SAVE of the reversed pins makes its own route)");
            Assert.IsNull(list.FindEitherWay(B, A, "cycling", out reversed), "the profile must match");
            Assert.IsFalse(reversed);

            // Saved both ways: each direction drives its own route.
            var back = list.Add("Geilo → Lillehammer", B, A, "driving", 12000, new DateTime(2026, 12, 11, 9, 5, 0, DateTimeKind.Utc));
            Assert.AreSame(back, list.FindEitherWay(B, A, "driving", out reversed)); Assert.IsFalse(reversed);
        }

        [Test]
        public void AMyRoutesRowCarriesItsEndsSoTheOneRouteListCanNameAndDrawIt()
        {
            var list = new SavedRouteList(new Storage().Get, (k, v) => { });
            var r = list.Add("Kveldstur", new LatLon(61.1150049, 10.4660051), B, "driving", 12345, new DateTime(2026, 12, 11, 9, 0, 0, DateTimeKind.Utc));
            var row = Json.ParseObject(Json.Stringify(GameController.RouteRow(r)));   // as the route screen receives it
            Assert.AreEqual(r.Id, row.Str("id")); Assert.AreEqual("Kveldstur", row.Str("name")); Assert.AreEqual(r.Info(), row.Str("info"));
            var a = row.Arr("a"); var b = row.Arr("b");
            Assert.AreEqual(61.115, Convert.ToDouble(a[0]), 1e-9, "5 decimals, about 1 m"); Assert.AreEqual(10.46601, Convert.ToDouble(a[1]), 1e-9);
            Assert.AreEqual(B.Lat, Convert.ToDouble(b[0]), 1e-9, "b is the finish: DRIVE goes a → b, ⇄ b → a"); Assert.AreEqual(B.Lon, Convert.ToDouble(b[1]), 1e-9);
            Assert.AreEqual(false, row.Get("cached"), "not downloaded yet: no ✓");
            r.Status = "done";
            Assert.AreEqual(true, Json.ParseObject(Json.Stringify(GameController.RouteRow(r))).Get("cached"), "fully in the cache: ✓ in the list");
        }

        [Test]
        public void ASavedLineGoesToTheMapAsLatLonPairsInDrivingOrderAndAMissingOneAsEmpty()
        {
            var line = new List<LatLon> { new LatLon(61.1, 10.4), new LatLon(61.2000049, 10.5), new LatLon(61.3, 10.6000051) };
            var pts = Json.Parse(Json.Stringify(GameController.LinePoints(line))) as List<object>;
            Assert.IsNotNull(pts); Assert.AreEqual(3, pts.Count);
            var mid = (List<object>)pts[1]; var last = (List<object>)pts[2];
            Assert.AreEqual(61.2, Convert.ToDouble(mid[0]), 1e-9); Assert.AreEqual(10.5, Convert.ToDouble(mid[1]), 1e-9);
            Assert.AreEqual(10.60001, Convert.ToDouble(last[1]), 1e-9, "the order is kept: the map reverses it for ⇄");
            Assert.AreEqual("[]", Json.Stringify(GameController.LinePoints(null)), "the cache lost it: the map draws a straight hint");
        }

        [Test]
        public void ATypedRouteNameIsTrimmedAndCappedAndEmptyMeansNone()
        {
            Assert.IsNull(GameController.TypedName(null));
            Assert.IsNull(GameController.TypedName("   "));
            Assert.AreEqual("Kveldstur", GameController.TypedName("  Kveldstur "));
            Assert.AreEqual(60, GameController.TypedName(new string('x', 80)).Length);
        }
    }
}
