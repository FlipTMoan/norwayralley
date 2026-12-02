using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using AOT;

namespace Rally.Geo
{
    /// <summary>
    /// Where baked track records live (plan_20261130_baked_tracks §2): plain key → bytes, no LRU, no pins, no kinds. Bakes
    /// belong to a saved route and are deleted with it, never evicted, so they are kept apart from <see cref="GeoCache"/>.
    /// Keys: <c>{routeId}/C{i}_{j}</c>, <c>{routeId}/F{i}_{j}</c>, <c>{routeId}/manifest</c>, shared <c>FACE:{key}</c>.
    /// </summary>
    public interface IBakeStore
    {
        /// <summary>The stored bytes, or null when there is no such key.</summary>
        Task<byte[]> Get(string key);
        Task Put(string key, byte[] value);
        Task Delete(string key);
        /// <summary>Every key that starts with <paramref name="prefix"/> (all with ""), sorted ordinally; values are not read.</summary>
        Task<List<string>> Keys(string prefix);
    }

    /// <summary>In memory (tests).</summary>
    public sealed class MemoryBakeStore : IBakeStore
    {
        readonly Dictionary<string, byte[]> map = new Dictionary<string, byte[]>();
        public Task<byte[]> Get(string key) => Task.FromResult(map.TryGetValue(key, out var v) ? v : null);
        public Task Put(string key, byte[] value) { map[key] = value; return Task.CompletedTask; }
        public Task Delete(string key) { map.Remove(key); return Task.CompletedTask; }
        public Task<List<string>> Keys(string prefix) => Task.FromResult(map.Keys.Where(k => k.StartsWith(prefix ?? "", StringComparison.Ordinal)).OrderBy(k => k, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// Editor, standalone and surveys: one file per key under <c>Application.persistentDataPath/rally-bakes</c>, the key escaped
    /// into the file name (<see cref="Uri.EscapeDataString"/>: '/' and ':' become %2F and %3A), so listing needs no index.
    /// A torn write is caught by the record's CRC.
    /// </summary>
    public sealed class FileBakeStore : IBakeStore
    {
        readonly string root;

        public FileBakeStore(string root) { this.root = root; Directory.CreateDirectory(root); }

        public static FileBakeStore Default() => new FileBakeStore(Path.Combine(UnityEngine.Application.persistentDataPath, "rally-bakes"));

        string PathOf(string key) => Path.Combine(root, Uri.EscapeDataString(key) + ".bake");

        public Task<byte[]> Get(string key)
        {
            var p = PathOf(key);
            return Task.FromResult(File.Exists(p) ? File.ReadAllBytes(p) : null);
        }

        public Task Put(string key, byte[] value) { File.WriteAllBytes(PathOf(key), value); return Task.CompletedTask; }

        public Task Delete(string key) { File.Delete(PathOf(key)); return Task.CompletedTask; }

        public Task<List<string>> Keys(string prefix)
        {
            var keys = new List<string>();
            foreach (var f in Directory.GetFiles(root, "*.bake"))
            {
                var k = Uri.UnescapeDataString(Path.GetFileNameWithoutExtension(f));
                if (k.StartsWith(prefix ?? "", StringComparison.Ordinal)) keys.Add(k);
            }
            keys.Sort(StringComparer.Ordinal);
            return Task.FromResult(keys);
        }
    }

    /// <summary>
    /// The browser: IndexedDB database <c>rally-bakes</c>, store <c>records</c> (<c>Plugins/WebGL/bake.jslib</c>), the record
    /// bytes as an ArrayBuffer under its key. Not the <c>rally-cache</c> database the JS game shares (no version bump there),
    /// and listing uses <c>getAllKeys</c>, which reads no values (RallyIdbList reads every value: lessons 2026-11-23).
    /// Calls complete Tasks from static callbacks by request id, as <see cref="IdbBackend"/> does; outside WebGL every call
    /// answers "unavailable" (empty).
    /// </summary>
    public sealed class IdbBakeStore : IBakeStore
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void RallyBakeGet(int id, string key, GetCallback cb);
        [DllImport("__Internal")] static extern void RallyBakePut(int id, string key, byte[] value, int length, BoolCallback cb);
        [DllImport("__Internal")] static extern void RallyBakeDelete(int id, string key, BoolCallback cb);
        [DllImport("__Internal")] static extern void RallyBakeKeys(int id, string prefix, StringCallback cb);
        [DllImport("__Internal")] static extern void RallyBakeFree(IntPtr ptr);
#else
        static void RallyBakeGet(int id, string key, GetCallback cb) => cb(id, 0, IntPtr.Zero, 0);
        static void RallyBakePut(int id, string key, byte[] value, int length, BoolCallback cb) => cb(id, 0);
        static void RallyBakeDelete(int id, string key, BoolCallback cb) => cb(id, 0);
        static void RallyBakeKeys(int id, string prefix, StringCallback cb) => cb(id, "[]");
        static void RallyBakeFree(IntPtr ptr) { }
#endif

        public delegate void BoolCallback(int id, int ok);
        public delegate void StringCallback(int id, string json);
        /// <summary>found, value pointer + length (malloc'd by JS; freed here).</summary>
        public delegate void GetCallback(int id, int found, IntPtr value, int length);

        static readonly Dictionary<int, object> waiting = new Dictionary<int, object>();
        static int nextId = 1;

        static int Register<T>(TaskCompletionSource<T> tcs) { int id = nextId++; waiting[id] = tcs; return id; }
        static TaskCompletionSource<T> Take<T>(int id)
        {
            if (!waiting.TryGetValue(id, out var o)) return null;
            waiting.Remove(id);
            return (TaskCompletionSource<T>)o;
        }

        [MonoPInvokeCallback(typeof(BoolCallback))]
        static void OnBool(int id, int ok) => Take<bool>(id)?.TrySetResult(ok != 0);

        [MonoPInvokeCallback(typeof(StringCallback))]
        static void OnString(int id, string json) => Take<string>(id)?.TrySetResult(json);

        [MonoPInvokeCallback(typeof(GetCallback))]
        static void OnGet(int id, int found, IntPtr value, int length)
        {
            var tcs = Take<byte[]>(id);
            if (tcs == null) return;
            if (found == 0) { tcs.TrySetResult(null); return; }
            var bytes = new byte[length];
            if (length > 0) Marshal.Copy(value, bytes, 0, length);
            RallyBakeFree(value);
            tcs.TrySetResult(bytes);
        }

        public async Task<byte[]> Get(string key)
        {
            await ParseBudget.EnterRead();   // records are megabytes: a few reads at a time, as for the cache (WebGL OOM, 2026-11-23)
            try
            {
                var tcs = new TaskCompletionSource<byte[]>();
                RallyBakeGet(Register(tcs), key, OnGet);
                return await tcs.Task;
            }
            finally { ParseBudget.LeaveRead(); }
        }

        public async Task Put(string key, byte[] value)
        {
            var tcs = new TaskCompletionSource<bool>();
            RallyBakePut(Register(tcs), key, value, value.Length, OnBool);
            if (!await tcs.Task) throw new InvalidOperationException("IndexedDB bake put failed");
        }

        public async Task Delete(string key)
        {
            var tcs = new TaskCompletionSource<bool>();
            RallyBakeDelete(Register(tcs), key, OnBool);
            await tcs.Task;
        }

        public async Task<List<string>> Keys(string prefix)
        {
            var tcs = new TaskCompletionSource<string>();
            RallyBakeKeys(Register(tcs), prefix ?? "", OnString);
            var keys = new List<string>();
            if (Json.Parse(await tcs.Task) is List<object> rows) foreach (var r in rows) if (r is string s) keys.Add(s);
            keys.Sort(StringComparer.Ordinal);
            return keys;
        }
    }
}
