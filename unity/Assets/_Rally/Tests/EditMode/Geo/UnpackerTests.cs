using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using Rally.Core;
using Rally.Geo;
using UnityEngine;

namespace Rally.Tests.Geo
{
    /// <summary>
    /// The map data unpacked by a worker (owner 2026-12-26: "Threaded unpacking"; Rally.Geo.Unpacker, WebGLTemplates/Rally/lib/unpack.js). The real worker code runs here in node
    /// (unity/Tools/unpack-host.mjs): every height and every byte must have the same bits as the C# code's, or tiles made in the two ways would not meet. And a worker that fails must cost nothing but time.
    /// </summary>
    public class UnpackerTests : NoSyncContext
    {
        /// <summary>The worker's own code in a node process; answers while Post waits.</summary>
        sealed class Node : Unpacker.IPort, IDisposable
        {
            [Serializable] sealed class Line { public int id = 0, ok = 0; public double ms = 0; public string b64 = null, error = null; }
            readonly Process p;
            public readonly Dictionary<string, int> Jobs = new Dictionary<string, int>();
            public double Ms;
            public Node()
            {
                p = Process.Start(new ProcessStartInfo("node", "\"" + Path.GetFullPath(Path.Combine(Application.dataPath, "../Tools/unpack-host.mjs")) + "\"")
                    { RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false });
            }
            public bool Start() => true;
            public void Post(int id, string op, double[] a, byte[] bytes, int from, int length)
            {
                Jobs[op] = Jobs.TryGetValue(op, out int n) ? n + 1 : 1;
                p.StandardInput.WriteLine("{\"id\":" + id + ",\"op\":\"" + op + "\",\"a\":[" + string.Join(",", Array.ConvertAll(a, x => x.ToString("R", System.Globalization.CultureInfo.InvariantCulture)))
                    + "],\"b64\":\"" + (length > 0 ? Convert.ToBase64String(bytes, from, length) : "") + "\"}");
                p.StandardInput.Flush();
                var r = JsonUtility.FromJson<Line>(p.StandardOutput.ReadLine());
                Ms += r.ms;
                UnpackerTests.Reply(r.id, r.ok != 0, string.IsNullOrEmpty(r.b64) ? null : Convert.FromBase64String(r.b64), r.error);
            }
            public void Dispose() { try { p.StandardInput.Close(); if (!p.WaitForExit(3000)) p.Kill(); } catch { } p.Dispose(); }
        }

        static void Reply(int id, bool ok, byte[] bytes, string error)
        {
            if (bytes == null) { Unpacker.Answer(id, ok, IntPtr.Zero, 0, 1, error); return; }
            var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
            try { Unpacker.Answer(id, ok, pin.AddrOfPinnedObject(), bytes.Length, 1, error); } finally { pin.Free(); }
        }

        /// <summary>A worker as bad as asked for.</summary>
        sealed class Bad : Unpacker.IPort
        {
            public Action<int, string> On;
            public int Posts;
            public bool Starts = true;
            public bool Start() => Starts;
            public void Post(int id, string op, double[] a, byte[] bytes, int from, int length) { Posts++; On(id, op); }
        }

        sealed class Flat : IDemSource
        {
            public int Calls;
            public Task<HeightGrid> Fetch(Bounds25833 b, float cellM, CancellationToken ct, ProgressCallback progress = null)
            {
                Calls++;
                int n = (int)Math.Round(b.Width / cellM) + 1;
                var g = new HeightGrid(n, cellM, b.Min);
                for (int i = 0; i < n * n; i++) g.Heights[i] = 42f;
                return Task.FromResult(g);
            }
        }

        static string Fixtures => Path.Combine(Application.dataPath, "_Rally/Tests/EditMode/Geo/Fixtures");
        static string Fine => Path.Combine(Fixtures, "Fine/data");

        [SetUp] public void NoFrame() { WorkBudget.Reset(); Unpacker.Use(null); }
        [TearDown] public void NoWorker() => Unpacker.Use(null);

        static float[] Fetch(string data, Bounds25833 b, float cellM, out int service)
        {
            var inner = new Flat();
            using (var g = new BundleDem(BundleSource.InDirectory(data), inner).Fetch(b, cellM, CancellationToken.None).Sync()) { service = inner.Calls; return g.Heights.ToArray(); }
        }

        /// <summary><paramref name="exact"/>: to the last bit. Not for the coarse tiles in the editor: Mono works out float expressions in double, the web build and the worker in float (TheDetailIsTheSameToTheBit runs in .NET; in the browser &amp;probe logs checksums).</summary>
        static void Same(float[] game, float[] worker, string what, bool exact = true)
        {
            Assert.AreEqual(game.Length, worker.Length, what);
            for (int i = 0; i < game.Length; i++)
                if (exact ? BitConverter.SingleToInt32Bits(game[i]) != BitConverter.SingleToInt32Bits(worker[i]) : Math.Abs(game[i] - worker[i]) > 0.001f) Assert.Fail($"{what}: height {i}: the game {game[i]:R}, the worker {worker[i]:R}");
        }

        static Node Started()
        {
            try { var n = new Node(); Unpacker.Use(n); return n; } catch (System.ComponentModel.Win32Exception) { Assert.Ignore("no node on this machine"); return null; }
        }

        /// <summary>Every fine tile of the fixtures, and with RALLY_BUNDLE (a bundle folder) forty coarse and forty fine tiles over the whole country and all map layers of twenty cells.</summary>
        [Test]
        public void TheWorkersNumbersAreTheGames()
        {
            var asks = new List<(string data, Bounds25833 b, float cell)>();
            void FineTiles(string data, int most)
            {
                var files = Directory.GetFiles(Path.Combine(data, "fine"), "*.gtfn"); Array.Sort(files, StringComparer.Ordinal);
                var pick = new System.Random(3); int got = 0;
                for (int t = 0; t < 4000 && got < most; t++)
                {
                    var f = files[most > 1000 ? t / 64 % files.Length : pick.Next(files.Length)];
                    var ij = Path.GetFileNameWithoutExtension(f).Split('_'); int k = most > 1000 ? t % 64 : pick.Next(64);
                    if (most > 1000 && t >= 64 * files.Length) break;
                    if (!new FineBlock(File.ReadAllBytes(f)).Has(k % 8, k / 8)) continue;
                    double e = int.Parse(ij[0]) * 2048.0 + k % 8 * 256, n = int.Parse(ij[1]) * 2048.0 + k / 8 * 256;
                    asks.Add((data, new Bounds25833(e, n, e + 256, n + 256), 1f)); got++;
                }
            }
            FineTiles(Fine, 5000);
            var real = Environment.GetEnvironmentVariable("RALLY_BUNDLE");
            if (!string.IsNullOrEmpty(real))
            {
                FineTiles(real, 40);
                var cells = Directory.GetFiles(Path.Combine(real, "dem"), "*.gtdm"); Array.Sort(cells, StringComparer.Ordinal);
                var pick = new System.Random(5);
                for (int t = 0; t < 40; t++)
                {
                    var ij = Path.GetFileNameWithoutExtension(cells[pick.Next(cells.Length)]).Split('_');
                    double e = int.Parse(ij[0]) * 8192.0 + pick.Next(4) * 2048, n = int.Parse(ij[1]) * 8192.0 + pick.Next(4) * 2048;
                    asks.Add((real, new Bounds25833(e, n, e + 2048, n + 2048), 8f));
                }
            }
            Assert.Greater(asks.Count, 0);
            var game = new List<(float[] h, int service)>(); var watch = Stopwatch.StartNew();
            foreach (var (data, b, cell) in asks) { WorkBudget.Reset(); var h = Fetch(data, b, cell, out int s); game.Add((h, s)); }
            double gameMs = watch.Elapsed.TotalMilliseconds;
            using (var node = Started())
            {
                for (int k = 0; k < asks.Count; k++)
                {
                    var h = Fetch(asks[k].data, asks[k].b, asks[k].cell, out int s);
                    Assert.AreEqual(game[k].service, s, "Kartverket asked as before");
                    Same(game[k].h, h, $"tile {asks[k].b.MinE:0} {asks[k].b.MinN:0} ({asks[k].cell} m)", asks[k].cell < 4f);
                }
                Assert.Greater(node.Jobs["fine"], 0); if (!string.IsNullOrEmpty(real)) Assert.Greater(node.Jobs["coarse"], 20);
                Assert.AreEqual(0, Unpacker.Counts.failed);
                TestContext.Out.WriteLine($"{asks.Count} tiles: the game {gameMs:0} ms, the worker {node.Ms:0} ms; jobs {string.Join(", ", node.Jobs)}");
            }
        }

        [Test]
        public void TheWorkerInflatesTheMapLayers()
        {
            var files = new List<string>(Directory.GetFiles(Fixtures, "*.gtnd", SearchOption.AllDirectories));
            var real = Environment.GetEnvironmentVariable("RALLY_BUNDLE");
            if (!string.IsNullOrEmpty(real)) foreach (var g in new[] { "osm", "nvdb", "roads" }) { var all = Directory.GetFiles(Path.Combine(real, g), "*.gtnd"); Array.Sort(all, StringComparer.Ordinal); for (int k = 0; k < 20; k++) files.Add(all[(k * 397 + 100) % all.Length]); }
            using (var node = Started())
            {
                int through = 0;
                foreach (var f in files)
                {
                    var bytes = File.ReadAllBytes(f);
                    var game = new GtndCell(bytes); var cell = new GtndCell(bytes);
                    foreach (var l in game.LayerNames)
                    {
                        int before = node.Jobs.TryGetValue("inflate", out int n) ? n : 0;
                        cell.Prepare(l).Sync();
                        if ((node.Jobs.TryGetValue("inflate", out n) ? n : 0) > before) through++;
                        CollectionAssert.AreEqual(game.Raw(l).ToArray(), cell.Raw(l).ToArray(), $"{Path.GetFileName(f)} {l}");
                    }
                }
                if (!string.IsNullOrEmpty(real)) Assert.Greater(through, 0, "some layers are worth the way");   // the fixtures' are all small
                Assert.AreEqual(0, Unpacker.Counts.failed);
            }
        }

        /// <summary>Whatever is wrong with the worker, the tile comes, the same as without one.</summary>
        [Test]
        public void AWorkerThatFailsCostsNothingButTime([Values("fails", "short", "gone", "none")] string how)
        {
            var b = FineTile(); var game = Fetch(Fine, b, 1f, out _);
            var bad = new Bad { Starts = how != "none" };
            bad.On = (id, op) =>
            {
                if (how == "fails") Reply(id, false, null, "broken");
                else if (how == "short") Reply(id, true, new byte[12], null);
                else { Unpacker.Answer(id, false, IntPtr.Zero, 0, 0, "no answer for 10 s"); Unpacker.Answer(0, false, IntPtr.Zero, 0, 0, "no answer for 10 s"); }
            };
            Unpacker.Use(bad);
            Assert.AreEqual(how != "none", Unpacker.On);
            Same(game, Fetch(Fine, b, 1f, out int s), how); Assert.AreEqual(0, s);
            Same(game, Fetch(Fine, b, 1f, out _), how + ", again");
            Assert.AreEqual(how == "none" ? 0 : how == "gone" ? 1 : 2, bad.Posts, "a worker that is gone is not asked again");
        }

        /// <summary>A tile asked for and no longer wanted while the worker had it: cancelled, nothing leaks into the next answer.</summary>
        [Test]
        public void ALateAnswerToACancelledTileIsDropped()
        {
            var ids = new List<int>(); Unpacker.Use(new Bad { On = (id, op) => ids.Add(id) });
            var stop = new CancellationTokenSource();
            var t = new BundleDem(BundleSource.InDirectory(Fine), new Flat()).Fetch(FineTile(), 1f, stop.Token);
            Assert.IsFalse(t.IsCompleted); Assert.AreEqual(1, ids.Count);
            stop.Cancel();
            Reply(ids[0], true, new byte[257 * 257 * 4], null);
            Assert.Throws<OperationCanceledException>(() => t.GetAwaiter().GetResult());
            Assert.DoesNotThrow(() => Reply(ids[0], true, new byte[4], null), "an answer twice");
        }

        static Bounds25833 FineTile()
        {
            var files = Directory.GetFiles(Path.Combine(Fine, "fine"), "*.gtfn"); Array.Sort(files, StringComparer.Ordinal);
            var ij = Path.GetFileNameWithoutExtension(files[0]).Split('_'); var block = new FineBlock(File.ReadAllBytes(files[0]));
            for (int k = 0; k < 64; k++)
                if (block.Has(k % 8, k / 8)) { double e = int.Parse(ij[0]) * 2048.0 + k % 8 * 256, n = int.Parse(ij[1]) * 2048.0 + k / 8 * 256; return new Bounds25833(e, n, e + 256, n + 256); }
            throw new InvalidOperationException("no tile in the fixture");
        }
    }
}
