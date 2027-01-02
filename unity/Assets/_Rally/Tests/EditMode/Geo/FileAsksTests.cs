using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Gameplay;
using Rally.Geo;
using UnityEngine;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// A map file that fails for the connection's sake is asked for until it is here (2 Jan 2027, <see cref="FileAsks"/>; owner's phone, Maridalsveien): the roads come, and the public servers are asked only for a file we do not have.
    /// </summary>
    public class FileAsksTests : NoSyncContext
    {
        static string Data => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures/Bundle/data");
        static readonly Bounds25833 Lillehammer = new Bounds25833(261000, 6792500, 263000, 6793600);

        /// <summary>The fixture bundle behind a server that answers as the test says; the waits pass at once on a clock of their own.</summary>
        sealed class Site
        {
            public double Now = 100; public readonly List<double> Waited = new List<double>(); public readonly List<string> Asked = new List<string>(); public readonly List<int> Timeouts = new List<int>(); public Func<string, int, Exception> Fails = (path, n) => null; public readonly BundleSource Bundle;
            public Action Waiting;
            public Site(IGeoCache cache = null)
            {
                Bundle = BundleSource.AtUrl("http://bundle.test/", cache);
                Bundle.Asks.Clock = () => Now;
                Bundle.Asks.Delay = (s, ct) => { Waited.Add(s); Waiting?.Invoke(); Now += s; return Task.CompletedTask; };
                Bundle.Asks.Get = (url, ms) =>
                {
                    string path = url.Substring("http://bundle.test/".Length).Split('?')[0]; Asked.Add(path); Timeouts.Add(ms);
                    var e = Fails(path, Asked.Count(p => p == path)); if (e != null) return Task.FromException<byte[]>(e);
                    string file = Path.Combine(Data, path); return File.Exists(file) ? Task.FromResult(File.ReadAllBytes(file)) : Task.FromException<byte[]>(new HttpException("HTTP 404", 404));
                };
            }
            public int RoadsIn() => Bundle.OverpassRoads(LatLonBounds.Of(Lillehammer)).Sync().elements?.Count ?? -1;
            public int RoadAsks => Asked.Count(p => p.StartsWith("roads/"));
        }

        static int Whole() { int n = BundleSource.InDirectory(Data).OverpassRoads(LatLonBounds.Of(Lillehammer)).Sync().elements.Count; Assert.Greater(n, 0); return n; }
        static Exception Lost => new HttpException("Cannot connect to destination host");

        [Test]
        public void TheRoadsComeAfterOneAndAfterThreeFailures([Values(1, 3)] int times)
        {
            var site = new Site(); site.Fails = (path, n) => path.StartsWith("roads/") && n <= times ? Lost : null;
            Assert.AreEqual(Whole(), site.RoadsIn()); Assert.AreEqual(times + 1, site.Asked.Count(p => p == site.Asked.First(x => x.StartsWith("roads/")))); CollectionAssert.AreEqual(FileAsks.Waits.Take(times), site.Waited.Take(times));
            Assert.AreEqual("", site.Bundle.Asks.Report(), "nothing on its way any more");
        }

        [Test]
        public void TheRoadsComeWhenTheConnectionIsBackAfterFortySeconds()
        {
            var site = new Site(); double start = site.Now; site.Fails = (path, n) => path.StartsWith("roads/") && site.Now < start + 40 ? Lost : null; string seen = ""; double longest = 0;
            site.Waiting = () => { seen = site.Bundle.Asks.Report(); longest = Math.Max(longest, site.Bundle.Asks.Longest(FileAsks.ForRoads)); };
            Assert.AreEqual(Whole(), site.RoadsIn()); CollectionAssert.AreEqual(new double[] { 1, 3, 10, 15, 15 }, site.Waited.Take(5)); Assert.Less(site.Now - start, 60);
            StringAssert.Contains("roads/", seen); StringAssert.Contains("failed 5x", seen); Assert.Greater(longest, 25, "the HUD says so");
        }

        [Test]
        public void AFileTheServerDoesNotHaveIsAskedOnceAndTheLiveServiceNext()
        {
            var site = new Site(); site.Fails = (path, n) => path.StartsWith("roads/") ? new HttpException("HTTP 404", 404) : null;
            Assert.AreEqual(-1, site.RoadsIn(), "null: ask Overpass"); Assert.IsEmpty(site.Waited);
            int asked = site.RoadAsks; site.Fails = (path, n) => null;
            Assert.AreEqual(Whole(), site.RoadsIn(), "the failure is not kept: the next who asks gets the file"); Assert.Greater(site.RoadAsks, asked);
        }

        [Test]
        public void WhatCannotBeReadIsNotKeptEither()
        {
            var site = new Site(); var get = site.Bundle.Asks.Get; bool broken = true; site.Bundle.Asks.Get = (url, ms) => broken && url.Contains("/roads/") ? Task.FromResult(new byte[] { 1, 2, 3 }) : get(url, ms);
            Assert.AreEqual(-1, site.RoadsIn()); broken = false; Assert.AreEqual(Whole(), site.RoadsIn());
        }

        [Test]
        public void EveryKindOfFileIsAskedForAgain()
        {
            // Each file fails once, the manifest and the dictionaries too.
            var site = new Site(); site.Fails = (path, n) => n == 1 && File.Exists(Path.Combine(Data, path)) ? Lost : null; var dir = BundleSource.InDirectory(Data); var b = LatLonBounds.Of(Lillehammer);
            Assert.AreEqual(Whole(), site.RoadsIn()); Assert.AreEqual(dir.OverpassFeatures(b).Sync().elements?.Count, site.Bundle.OverpassFeatures(b).Sync().elements?.Count, "features");
            Assert.AreEqual(dir.NvdbObjects(96, Lillehammer).Sync()?.Count, site.Bundle.NvdbObjects(96, Lillehammer).Sync()?.Count, "signs");
            foreach (var path in site.Asked.Distinct().Where(p => File.Exists(Path.Combine(Data, p)))) Assert.AreEqual(2, site.Asked.Count(p => p == path), path);
        }

        [Test]
        public void ThroughTheCacheTooAndOnlyOnceForAll()
        {
            var site = new Site(new GeoCache(new MemoryBackend())); site.Fails = (path, n) => path.StartsWith("roads/") && n <= 2 ? Lost : null;
            Assert.AreEqual(Whole(), site.RoadsIn()); int asked = site.RoadAsks; Assert.AreEqual(Whole(), site.RoadsIn()); Assert.AreEqual(asked, site.RoadAsks);
        }

        [Test]
        public void ASlowFileGetsMoreTimeAndItIsGivenUpInTheEnd()
        {
            var site = new Site(); site.Fails = (path, n) => path.StartsWith("roads/") ? new HttpException("Request timeout", 0, true) : null; double start = site.Now;
            Assert.AreEqual(-1, site.RoadsIn(), "then the live service"); Assert.That(site.Now - start, Is.InRange(FileAsks.GiveUp, 4 * FileAsks.GiveUp));
            Assert.AreEqual(FileAsks.LongestTimeoutMs, site.Timeouts.Max());
        }

        [Test]
        public void RetryAsksAtOnce()
        {
            var site = new Site(); int n = 0; site.Fails = (path, k) => path.StartsWith("roads/") && n == 0 ? Lost : null; var held = new TaskCompletionSource<bool>();
            site.Bundle.Asks.Delay = (s, ct) => { ct.Register(() => held.TrySetCanceled()); return held.Task; };
            var roads = site.Bundle.OverpassRoads(LatLonBounds.Of(Lillehammer)); Assert.IsFalse(roads.IsCompleted, "waits to ask again"); n = 1; site.Bundle.Asks.AskNow(); Assert.AreEqual(Whole(), roads.Sync().elements.Count);
        }

        [Test]
        public void OnlyTheConnectionsFailuresAreWorthAskingAgain()
        {
            foreach (long status in new long[] { 0, 408, 429, 500, 503 }) Assert.IsTrue(FileAsks.Again(new HttpException("x", status)), status.ToString());
            foreach (long status in new long[] { 400, 403, 404, 410 }) Assert.IsFalse(FileAsks.Again(new HttpException("x", status)), status.ToString());
            Assert.IsFalse(FileAsks.Again(new InvalidDataException("x")));
        }
    }
}
