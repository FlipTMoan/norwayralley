using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// The map data unpacked off the thread that draws (owner 2026-12-26: "Threaded unpacking"): C# has no threads in the web build, so a Web Worker
    /// (WebGLTemplates/Rally/lib/unpack.js, through Plugins/WebGL/unpack.jslib) does it: coarse terrain tiles with their detail, fine 1 m tiles, inflating the map layers. The same
    /// numbers bit for bit as the C# code, which does the work wherever there is no worker: the editor, an old browser, <c>&amp;worker=0</c>, a job that failed. A worker that breaks or says nothing for 10 s is given up.
    /// </summary>
    public static class Unpacker
    {
        /// <summary>The way to a worker; tests put their own here.</summary>
        public interface IPort
        {
            /// <summary>False: no worker on this device.</summary>
            bool Start();
            /// <summary>Hands a job over; it is answered once through <see cref="Answer"/>.</summary>
            void Post(int id, string op, double[] a, byte[] bytes, int from, int length);
        }

        /// <summary>The worker keeps this many terrain cells (0.6 MB each); more than a tile can ask for (BundleDem.MaxCellsPerTile).</summary>
        const int CellsThere = 18;

        delegate void Take(IntPtr ptr, int length);

        sealed class Job { public TaskCompletionSource<bool> Done = new TaskCompletionSource<bool>(); public Take Take; public string Op; }

        static readonly Dictionary<int, Job> jobs = new Dictionary<int, Job>();
        static readonly LinkedList<GtdmCell> there = new LinkedList<GtdmCell>();
        static float[] scratch = Array.Empty<float>();
        static IPort port;
        static bool? on;
        static int nextId = 1, nextCell = 1, answered, failed;
        static double workerMs;

        /// <summary>
        /// False on phones (GameController.PhoneBudget): a second thread of JavaScript has memory of its own, 82 MB at phone size on 26 Dec 2026 and no smoother drive there; <c>&amp;worker=1</c> tries it.
        /// </summary>
        public static bool Wanted = true;

        /// <summary>A worker is there and answers.</summary>
        public static bool On => on ??= Begin();

        /// <summary>Jobs answered, jobs that failed, and the worker's own time in ms, for the log.</summary>
        public static (int answered, int failed, double ms) Counts => (answered, failed, workerMs);

        static bool Begin()
        {
            if (port == null) port = WebPort();
            if (port == null) return false;
            string q = BrowserDom.UrlParams();
            bool ok = !q.Contains("worker=0") && (Wanted || q.Contains("worker=1")) && port.Start();
            RallyLog.Info(ok ? "unpack: in a background worker" : Wanted ? "unpack: no background worker here, unpacked by the game" : "unpack: by the game, to spare a phone's memory");
            return ok;
        }

        /// <summary>Tests: another way (null: none), everything forgotten.</summary>
        public static void Use(IPort p)
        {
            port = p; on = p == null ? false : (bool?)null;
            jobs.Clear(); answered = failed = 0; workerMs = 0;
            foreach (var c in there) c.WorkerId = 0;
            there.Clear();
        }

        static Task<bool> Ask(string op, double[] a, byte[] bytes, int from, int length, Take take)
        {
            int id = nextId++;
            var job = new Job { Take = take, Op = op };
            jobs[id] = job;
            port.Post(id, op, a, bytes, from, length);
            return job.Done.Task;
        }

        /// <summary>A job's answer (id 0: the worker is gone; its jobs have been answered). The bytes at <paramref name="ptr"/> are only there during the call.</summary>
        public static void Answer(int id, bool ok, IntPtr ptr, int length, double ms, string error)
        {
            if (id == 0) { if (on != false) RallyLog.Info($"unpack: the background worker is gone ({error}); the game unpacks by itself"); on = false; there.Clear(); return; }
            if (!jobs.TryGetValue(id, out var job)) return;
            jobs.Remove(id);
            workerMs += ms;
            if (ok)
            {
                long t0 = FrameProbe.Start();
                try { job.Take?.Invoke(ptr, length); } catch (Exception e) { ok = false; error = e.Message; }
                FrameProbe.Stop("unpack.take", t0);
            }
            if (ok) answered++;
            else if (failed++ < 5) RallyLog.Info($"unpack: {job.Op} failed in the worker ({error}); done by the game");
            if ((answered + failed) % 200 == 1) RallyLog.Info(string.Format(CultureInfo.InvariantCulture, "unpack: {0} jobs answered by the worker, {1} failed, {2:0} ms of work off the drawing thread", answered, failed, workerMs));
            job.Done.TrySetResult(ok);
        }

        /// <summary>The cell's number in the worker, sent there first when it is not.</summary>
        static int There(GtdmCell cell)
        {
            if (cell.WorkerId != 0) { there.Remove(cell); there.AddLast(cell); return cell.WorkerId; }
            cell.WorkerId = nextCell++;
            there.AddLast(cell);
            _ = Ask("cell", new double[] { cell.WorkerId }, cell.Packed, 0, cell.Packed.Length, null);
            return cell.WorkerId;
        }

        static void DropOld()
        {
            while (there.Count > CellsThere)
            {
                var old = there.First.Value;
                there.RemoveFirst();
                _ = Ask("drop", new double[] { old.WorkerId }, null, 0, 0, null);
                old.WorkerId = 0;
            }
        }

        static Take Into(HeightGrid grid) => (ptr, length) =>
        {
            int n = grid.Heights.Length;
            if (length != 4 * n) throw new InvalidOperationException($"{length} bytes for {n} heights");
            if (scratch.Length != n) scratch = new float[n];
            Marshal.Copy(ptr, scratch, 0, n);
            grid.Heights.CopyFrom(scratch);
        };

        /// <summary>A coarse tile's heights (BundleDem.Fetch's surface and detail) into <paramref name="grid"/>; false: not done, the caller does it.</summary>
        public static async Task<bool> Coarse(HeightGrid grid, int n, float cellM, double e0, double n0, int m, long oi0, long oj0, int w, int h, long ci0, long ci1, long cj0, long cj1, GtdmCell[] cells)
        {
            foreach (var c in cells) if (c != null && c.Packed != null && c.Version != 2) return false;
            var a = new double[13 + cells.Length];
            a[0] = n; a[1] = cellM; a[2] = e0; a[3] = n0; a[4] = m; a[5] = oi0; a[6] = oj0; a[7] = w; a[8] = h; a[9] = ci0; a[10] = ci1; a[11] = cj0; a[12] = cj1;
            for (int k = 0; k < cells.Length; k++) a[13 + k] = cells[k] == null ? -2 : cells[k].Packed == null ? -1 : There(cells[k]);
            var done = Ask("coarse", a, null, 0, 0, Into(grid));
            DropOld();
            return await done;
        }

        /// <summary>A fine tile's 257 × 257 heights (FineBlock.Tile and Fill) into <paramref name="grid"/>; false: not done.</summary>
        public static Task<bool> Fine(HeightGrid grid, FineBlock block, int col, int row)
        {
            var (from, length) = block.Span(col, row);
            return Ask("fine", Array.Empty<double>(), block.Bytes, from, length, Into(grid));
        }

        /// <summary>A deflate-raw block of <paramref name="rawLength"/> bytes; null: not done.</summary>
        public static async Task<Pieces<byte>> Inflate(byte[] bytes, int from, int length, int rawLength)
        {
            Pieces<byte> raw = null;
            bool ok = await Ask("inflate", new double[] { rawLength }, bytes, from, length, (ptr, got) =>
            {
                raw = new Pieces<byte>(got); int at = 0;
                raw.Fill((into, o, n) => { Marshal.Copy(ptr + at, into, o, n); at += n; return n; });
            });
            return ok && raw != null && raw.Length == rawLength ? raw : null;
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        delegate void AnswerCallback(int id, int ok, IntPtr ptr, int length, double ms, IntPtr error);
        [DllImport("__Internal")] static extern int RallyUnpackStart(AnswerCallback cb, string version);
        [DllImport("__Internal")] static extern void RallyUnpackPost(int id, string op, double[] a, int count, IntPtr bytes, int length);
        [DllImport("__Internal")] static extern void RallyUnpackFree(IntPtr ptr);

        [AOT.MonoPInvokeCallback(typeof(AnswerCallback))]
        static void OnAnswer(int id, int ok, IntPtr ptr, int length, double ms, IntPtr error)
        {
            try { Answer(id, ok != 0, ptr, length, ms, error == IntPtr.Zero ? null : Marshal.PtrToStringUTF8(error)); }
            catch (Exception e) { UnityEngine.Debug.LogException(e); }
            finally { if (ptr != IntPtr.Zero) RallyUnpackFree(ptr); }
        }

        sealed class Web : IPort
        {
            public bool Start() => RallyUnpackStart(OnAnswer, UnityEngine.Application.buildGUID) != 0;
            public void Post(int id, string op, double[] a, byte[] bytes, int from, int length)
            {
                if (length == 0) { RallyUnpackPost(id, op, a, a.Length, IntPtr.Zero, 0); return; }
                var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
                try { RallyUnpackPost(id, op, a, a.Length, pin.AddrOfPinnedObject() + from, length); } finally { pin.Free(); }
            }
        }

        static IPort WebPort() => new Web();
#else
        static IPort WebPort() => null;
#endif
    }
}
