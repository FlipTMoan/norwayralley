using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// Port of cache.js <c>createCache</c>: every geodata answer (DEM tiles, Overpass, NVDB, SR16, OSRM, map tiles, bundle cells)
    /// is stored under its canonical URL and stays on the machine (owner, 2026-12-11: "not removed unless versioning requires it or
    /// user asks for it"). Nothing is evicted: the only deletions are a damaged entry fetched again, the version sweep
    /// (<see cref="Sweep"/>, entries no reader asks for any more) and the player's CLEAR (<see cref="Clear"/>,
    /// <see cref="ClearUnpinned"/>). When the store reaches its write limit (<see cref="Budget"/>: at most 32 GB, never filling the
    /// disk past 90 %) or refuses a write for lack of room (QuotaExceededError), the cache is <see cref="Full"/>: new answers are
    /// used but not stored, the game keeps playing from the network, and the HUD suggests CLEAR. Entries pinned by a saved route
    /// (<see cref="Pin"/>) are what CLEAR CACHE keeps. A hit never touches the network, which is both the speed-up and
    /// the resilience: a place driven once keeps working when a service is down. Parallel asks for one key share one load.
    /// </summary>
    public sealed class GeoCache : IGeoCache
    {
        /// <summary>The most the cache may ever hold (user, 2026-11-18): 32 GB.</summary>
        public const long MaxBudget = 32L * 1024 * 1024 * 1024;
        public const long DefaultBudget = MaxBudget;
        /// <summary>Share of the disk (or of the browser quota) that is never filled by the cache.</summary>
        public const double KeepFreeFraction = 0.10;
        /// <summary>How often the room is measured again; also after every <see cref="RecheckBytes"/> written.</summary>
        public const double RecheckMs = 5 * 60 * 1000;
        public const long RecheckBytes = 256L * 1024 * 1024;
        double lastRoomCheck = double.NegativeInfinity;
        long writtenSinceCheck;
        bool checkingRoom;
        /// <summary>ms between "last used" timestamp updates of one entry, so hot keys do not rewrite the store every call (the JS game's
        /// cache.js still evicts by it on the shared origin).</summary>
        public const double TouchEveryMs = 60000;

        readonly ICacheBackend backend;
        readonly Func<double> now;
        readonly Dictionary<string, Task<byte[]>> pending = new Dictionary<string, Task<byte[]>>();
        long budget;
        long cap;                  // the most this cache may hold whatever the room: the constructor's budget, or SetBudget
        long bytes = -1;           // running total, counted on first use
        bool disabled;
        /// <summary>Writing has stopped: the write limit is reached or the store refused a write for lack of room.</summary>
        bool full, quotaHit;
        double fullSince;
        string fullWhy = "";

        public GeoCache(ICacheBackend backend, long budget = DefaultBudget, Func<double> nowMs = null)
        {
            this.backend = backend;
            this.budget = cap = budget;
            now = nowMs ?? (() => (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds);
        }

        /// <summary>The write limit: past it new answers are not stored (nothing stored is deleted).</summary>
        public long Budget => budget;

        /// <summary>True while new answers are not stored (the write limit is reached, or the store said it has no room).</summary>
        public bool Full => full;
        /// <summary>Why <see cref="Full"/> ("browser storage full", "32 GB limit reached"); empty when not full.</summary>
        public string FullWhy => full ? fullWhy : "";

        /// <summary>Set the write limit (tests, tools); nothing is deleted when the cache already holds more: writing stops.</summary>
        public Task SetBudget(long b)
        {
            budget = cap = Math.Max(0, b);
            if (bytes >= 0) CheckLimit(bytes);
            return Task.CompletedTask;
        }

        void MarkFull(string why, bool quota)
        {
            quotaHit |= quota;
            if (full) return;
            full = true; fullWhy = why; fullSince = now();
            RallyLog.Warn($"cache: {why}: new map data is used but not stored, nothing stored is deleted (CLEAR in SETTINGS frees room)");
        }

        void CheckLimit(long ours)
        {
            if (ours >= budget) MarkFull($"write limit {budget / 1073741824.0:0.0} GB reached", false);
            else if (full && !quotaHit) { full = false; RallyLog.Info($"cache: room again ({ours / 1048576} MB of {budget / 1073741824.0:0.0} GB), storing new map data"); }
        }

        /// <summary>
        /// The write limit for the room the store reports: at most <see cref="MaxBudget"/>, and never so much that the disk
        /// drops below 10 % free. With exact disk figures (editor, desktop) that is our bytes + free − 10 % of the
        /// disk; in a browser only the quota is known, so 10 % of the quota stays unused and other data of the
        /// origin counts against it. Both limits apply when both are known; unknown figures do not limit.
        /// </summary>
        public static long BudgetFor(StorageRoom room, long ours)
        {
            long b = MaxBudget;
            if (room.DiskTotal > 0 && room.DiskFree >= 0)
                b = Math.Min(b, Math.Max(0, ours + room.DiskFree - (long)(KeepFreeFraction * room.DiskTotal)));
            if (room.Quota > 0 && room.OriginUsage >= 0)
                b = Math.Min(b, Math.Max(0, (long)((1 - KeepFreeFraction) * room.Quota) - Math.Max(0, room.OriginUsage - ours)));
            return b;
        }

        /// <summary>Measure the room again and set the write limit from it; writing stops (nothing is deleted) when the disk filled up
        /// meanwhile, and starts again when there is room (after a refused write, only once the limit leaves room and
        /// <see cref="RecheckMs"/> has passed).</summary>
        public async Task RefreshBudget()
        {
            if (checkingRoom || disabled) return;
            checkingRoom = true;
            try
            {
                lastRoomCheck = now();
                writtenSinceCheck = 0;
                var room = await backend.Room();
                long ours = await Total();
                long next = Math.Min(cap, BudgetFor(room, ours));
                if (next != budget)
                {
                    string why = room.DiskTotal > 0 ? $"disk {room.DiskFree / 1073741824.0:0.0} GB free of {room.DiskTotal / 1073741824.0:0.0} GB, 10 % kept free"
                        : room.Quota > 0 ? $"browser quota {room.Quota / 1073741824.0:0.0} GB, {room.OriginUsage / 1073741824.0:0.00} GB used, 10 % kept free"
                        : "disk size unknown";
                    RallyLog.Info($"cache: write limit {next / 1073741824.0:0.0} GB ({why}; at most {MaxBudget / 1073741824} GB; nothing is deleted)");
                }
                budget = next;
                if (quotaHit && ours < budget && now() - fullSince >= RecheckMs) quotaHit = false;   // try writing again, once
                CheckLimit(ours);
            }
            catch (Exception e) { RallyLog.Info($"cache: could not measure the storage room ({e.Message}); keeping {budget / 1073741824.0:0.0} GB"); }
            finally { checkingRoom = false; }
        }

        /// <summary>cache.js <c>sizeOf</c>: bytes as stored; text counts two bytes per UTF-16 unit like a JS string.</summary>
        public static long SizeOf(byte[] value, bool isText) => value == null ? 0 : isText ? 2L * System.Text.Encoding.UTF8.GetCharCount(value) : value.Length;

        /// <summary>Is the key stored? (No network, no LRU touch, not counted.)</summary>
        public async Task<bool> Contains(string key)
        {
            if (disabled) return false;
            try { return await backend.Get(key) != null; }
            catch { return false; }
        }

        readonly Dictionary<string, int[]> counts = new Dictionary<string, int[]>();
        int countsVersion, countsLogged;

        void Count(string kind, int which)
        {
            if (!counts.TryGetValue(kind, out var c)) counts[kind] = c = new int[3];
            c[which]++; countsVersion++;
        }

        /// <summary>
        /// Per data type since the session started: answers from the cache, from the network, and asks the network had
        /// nothing for — e.g. "dem 38 cached / 0 fetched · osmroads 0 / 9 · osm 38 / 0"; null when nothing changed since
        /// the last call (the log writes it then).
        /// </summary>
        public string CountsIfChanged()
        {
            if (countsVersion == countsLogged) return null;
            countsLogged = countsVersion;
            var sb = new System.Text.StringBuilder();
            foreach (var kv in counts)
                sb.Append(sb.Length > 0 ? " · " : "").Append(kv.Key).Append(' ').Append(kv.Value[0]).Append(" cached / ").Append(kv.Value[1]).Append(" fetched")
                  .Append(kv.Value[2] > 0 ? $" / {kv.Value[2]} without answer" : "");
            return sb.ToString();
        }

        /// <summary>[cached, fetched, without answer] for a data type (tests).</summary>
        public (int cached, int fetched, int none) CountsOf(string kind)
            => counts.TryGetValue(kind, out var c) ? (c[0], c[1], c[2]) : (0, 0, 0);

        public Task<byte[]> Fetch(string key, Func<Task<byte[]>> loader, string kind, bool isText = false)
        {
            if (disabled) return loader();
            if (pending.TryGetValue(key, out var inFlight)) return inFlight;
            var run = Shared(key, Run(key, loader, kind, isText));
            if (!run.IsCompleted) pending[key] = run;
            return run;
        }

        async Task<byte[]> Shared(string key, Task<byte[]> run)
        {
            try { return await run; }
            finally { pending.Remove(key); }
        }

        async Task<byte[]> Run(string key, Func<Task<byte[]>> loader, string kind, bool isText)
        {
            CacheEntry hit = null;
            try { hit = await backend.Get(key); }
            catch (Exception e)
            {
                RallyLog.Warn($"cache read failed ({e.Message}); caching disabled");
                disabled = true;
            }
            if (hit != null && !Intact(hit.Value, kind, isText))
            {
                // Written damaged (a browser heap past 2 GB gave idb.jslib a negative pointer before 2026-12-06): a hit that
                // can never be read would stop its tile loading for good, so it is dropped and fetched again.
                RallyLog.Warn($"cache: damaged {kind} entry ({hit.Value.Length / 1024} KB) dropped, fetching it again");
                try { await backend.Delete(key); } catch { /* the fresh answer overwrites it anyway */ }
                if (bytes >= 0) bytes -= hit.Size;
                hit = null;
            }
            if (hit != null)
            {
                double t = now();
                if (t - hit.At > TouchEveryMs && !full) { hit.At = t; _ = Touch(hit); }
                RallyLog.Info($"cache: hit {kind} {hit.Value.Length / 1024} KB");
                Count(kind, 0);
                return hit.Value;
            }
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var value = await loader();
            if (value == null) { RallyLog.Info($"cache: miss {kind}, the network gave nothing after {watch.ElapsedMilliseconds} ms"); Count(kind, 2); return null; }
            Count(kind, 1);
            RallyLog.Info($"cache: miss {kind}, fetched {value.Length / 1024} KB in {watch.ElapsedMilliseconds} ms");
            long size = SizeOf(value, isText);
            if (full) return value;                                       // no room: played from the network, not stored
            if (bytes >= 0 && bytes + size > budget) { MarkFull($"write limit {budget / 1073741824.0:0.0} GB reached", false); return value; }
            try
            {
                // Stored first, counted after: the store's total is summed once per session by walking every entry, which in a
                // browser with a large cache (6 700 entries, 900 MB) took minutes, and every first answer of the session (the
                // start tiles' DTM) waited for it before it was stored and handed over (2026-11-22, seen in Chrome).
                await backend.Put(new CacheEntry { Key = key, Kind = kind, Value = value, IsText = isText, Size = size, At = now() });
                writtenSinceCheck += size;
                if (bytes < 0) { _ = CountLater(); return value; }   // the walk includes this entry
                bytes += size;
                // The disk fills with other things too: measure again every few minutes and every 256 MB we write.
                if (writtenSinceCheck >= RecheckBytes || now() - lastRoomCheck >= RecheckMs) _ = RefreshBudget();   // never between an answer and its caller
            }
            catch (CacheFullException e) { MarkFull(e.Message, true); }   // once: later answers skip the store until there is room
            catch (Exception e)
            {
                RallyLog.Info($"cache write skipped for {kind}: {e.Message}");
            }
            return value;
        }

        /// <summary>
        /// Can a stored value be what its type is (a cheap look at its first bytes): JSON text starts with <c>{</c> or <c>[</c>,
        /// a DTM tile with the TIFF (or BigTIFF) header, an SR16 tile with the PNG signature. Other types are not checked.
        /// </summary>
        public static bool Intact(byte[] v, string kind, bool isText)
        {
            if (v == null || v.Length == 0) return false;
            if (isText)
            {
                foreach (var c in v)
                {
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n') continue;
                    return c == '{' || c == '[';
                }
                return false;
            }
            if (kind == "dem") return v.Length >= 4 && ((v[0] == 'I' && v[1] == 'I' && (v[2] == 42 || v[2] == 43) && v[3] == 0) || (v[0] == 'M' && v[1] == 'M' && v[2] == 0 && (v[3] == 42 || v[3] == 43)));
            if (kind == "sr16") return v.Length >= 8 && v[0] == 0x89 && v[1] == 'P' && v[2] == 'N' && v[3] == 'G';
            return true;
        }

        async Task Touch(CacheEntry hit)
        {
            try { await backend.Put(hit); } catch { /* best effort, as in cache.js */ }
        }

        Task counting;

        /// <summary>The total, summed in the background (once), then the write limit checked.</summary>
        Task CountLater()
        {
            if (counting != null) return counting;
            return counting = Run();
            async Task Run()
            {
                try { CheckLimit(await Total()); }
                catch (Exception e) { RallyLog.Info($"cache: size count skipped ({e.Message})"); }
                finally { counting = null; }
            }
        }

        async Task<long> Total()
        {
            if (bytes >= 0) return bytes;
            long sum = 0;
            foreach (var e in await backend.ListByAge()) sum += e.Size;
            bytes = sum;
            return bytes;
        }

        public async Task<CacheStats> Stats()
        {
            var list = await backend.ListByAge();
            long sum = 0, pinned = 0;
            foreach (var e in list) { sum += e.Size; if (e.Pinned) pinned += e.Size; }
            bytes = sum;
            return new CacheStats(list.Count, sum, budget, pinned, full);
        }

        /// <summary>Mark the stored entry <paramref name="key"/> as used by saved route <paramref name="id"/>: CLEAR CACHE keeps it. False when it is not stored.</summary>
        public async Task<bool> Pin(string key, string id)
        {
            if (disabled) return false;
            try { return await backend.AddPin(key, id); }
            catch (Exception e) { RallyLog.Info($"cache: pin skipped ({e.Message})"); return false; }
        }

        /// <summary>Saved route <paramref name="id"/> is gone: its entries become plain entries again (nothing is deleted).</summary>
        public async Task Unpin(string id)
        {
            if (disabled) return;
            try { await backend.RemovePin(id); }
            catch (Exception e) { RallyLog.Info($"cache: unpin skipped ({e.Message})"); }
        }

        /// <summary>The player's CLEAR (all): every entry goes, saved routes' downloads too.</summary>
        public async Task Clear()
        {
            await backend.Clear();
            bytes = 0;
            full = quotaHit = false;
        }

        /// <summary>Keys deleted per store transaction by <see cref="Sweep"/> and <see cref="ClearUnpinned"/>.</summary>
        public const int DeleteBatch = 200;

        /// <summary>The player's CLEAR CACHE: every entry no saved route pins goes. Returns the entries deleted.</summary>
        public async Task<int> ClearUnpinned()
        {
            var r = await Sweep(e => !e.Pinned, "cleared by the player, MY ROUTES kept");
            full = quotaHit = false;
            return r.Entries;
        }

        /// <summary>What <see cref="Sweep"/> removed: entries, bytes and the saved routes that had pinned any of them.</summary>
        public readonly struct SweepResult
        {
            public readonly int Entries;
            public readonly long Bytes;
            public readonly HashSet<string> Pins;
            public SweepResult(int entries, long bytes, HashSet<string> pins) { Entries = entries; Bytes = bytes; Pins = pins; }
        }

        /// <summary>
        /// Delete every entry <paramref name="obsolete"/> picks, <see cref="DeleteBatch"/> keys per store transaction with
        /// <paramref name="pause"/> (default: one yield) between batches, so a sweep of thousands of entries does not stall a frame.
        /// The version sweep (Geo/Cache/CacheVersions) passes entries no reader asks for any more; nothing else is deleted here.
        /// </summary>
        public async Task<SweepResult> Sweep(Func<CacheEntryInfo, bool> obsolete, string why, Func<Task> pause = null)
        {
            var pins = new HashSet<string>();
            if (disabled) return new SweepResult(0, 0, pins);
            var list = await backend.ListByAge();
            var batch = new List<string>(DeleteBatch);
            int n = 0;
            long gone = 0, kept = 0;
            foreach (var e in list)
            {
                if (!obsolete(e)) { kept += e.Size; continue; }
                batch.Add(e.Key); n++; gone += e.Size;
                if (e.Pinned) foreach (var p in e.Pins.Split(',')) if (p.Length > 0) pins.Add(p);
                if (batch.Count < DeleteBatch) continue;
                await backend.DeleteMany(batch);
                batch.Clear();
                await (pause?.Invoke() ?? YieldOnce());
            }
            if (batch.Count > 0) await backend.DeleteMany(batch);
            if (bytes >= 0) bytes = Math.Max(0, bytes - gone);   // answers stored meanwhile stay counted
            if (n > 0) RallyLog.Info($"cache: removed {n} entries ({gone / 1048576.0:0.0} MB), {why}; {kept / 1048576.0:0.0} MB kept");
            return new SweepResult(n, gone, pins);
        }

        static async Task YieldOnce() => await Task.Yield();
    }
}
