using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Rally.Core;
using Rally.Geo;
using UnityEngine;
using UnityEngine.Profiling;

namespace Rally.Gameplay
{
    /// <summary>
    /// <c>&amp;memlog</c>: every 10 s the heap and the live objects by kind in the log ("mem:"), to find what grows (iPhone, 2026-12-16).
    /// </summary>
    public sealed partial class GameController
    {
        bool memLog;
        float nextMemLog;
        int memTicks;

        /// <summary>Managed bytes reachable from each field of the game and each static field of the Rally assemblies (estimate; each object counted once, first root wins).</summary>
        void Census()
        {
            long u0 = Profiler.GetMonoUsedSizeLong(), g0 = System.GC.GetTotalMemory(false);
            System.GC.Collect(); System.GC.WaitForPendingFinalizers(); System.GC.Collect();
            RallyLog.Info($"mem: census full GC: mono used {u0 >> 20} -> {Profiler.GetMonoUsedSizeLong() >> 20} MB, GC.GetTotalMemory {g0 >> 20} -> {System.GC.GetTotalMemory(true) >> 20} MB, heap {Profiler.GetMonoHeapSizeLong() >> 20} MB");
            // The road graph by field, its region networks and their pieces by field (tasks/plan_20261216_phone_memory.md, road arrays),
            // first: the walk of every root below can stop the page. &memlog=roads: only this.
            if (roads != null && !BrowserDom.UrlParams().Contains("memlog=statics"))
            {
                CensusFields("roads", new object[] { roads });
                var nets = (typeof(Rally.Roads.RoadGraph).GetField("networks", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(roads) as System.Collections.IDictionary)?.Values.Cast<object>().ToList();
                if (nets != null && nets.Count > 0)
                {
                    CensusFields("networks", nets);
                    CensusFields("pieces", nets.SelectMany(n => ((Rally.Roads.RoadNetwork)n).Pieces).Cast<object>());
                }
            }
            if (BrowserDom.UrlParams().Contains("memlog=roads")) return;
            if (BrowserDom.UrlParams().Contains("memlog=parts")) { CensusParts(); return; }
            byType = new Dictionary<string, long>();
            var seen = new HashSet<object>(RefEq.Instance);
            var sizes = new List<(string, long)>();
            bool statics = BrowserDom.UrlParams().Contains("memlog=statics");   // only the Rally assemblies' static fields: a walk a phone-sized page survives in Oslo
            if (!statics) foreach (var f in typeof(GameController).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            {
                long n = Walk(f.GetValue(this), seen);
                sizes.Add(("gc." + f.Name, n));
                if (n > (8 << 20)) RallyLog.Info($"mem: census root gc.{f.Name} {n >> 20}MB");
            }
            if (!statics) foreach (var mb in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
            {
                if (mb == null || mb is GameController) continue;
                long n = 0;
                foreach (var f in RefFields(mb.GetType())) { object v; try { v = f.GetValue(mb); } catch { continue; } n += Walk(v, seen); }
                if (n > (1 << 20)) { sizes.Add(("mb." + mb.GetType().Name, n)); RallyLog.Info($"mem: census root mb.{mb.GetType().Name} {n >> 20}MB"); }
            }
            {
                long n = statics ? 0 : Walk(System.Threading.SynchronizationContext.Current, seen);
                RallyLog.Info($"mem: census root syncContext {n >> 20}MB");
                sizes.Add(("syncContext", n));
            }
            if (!statics) foreach (var so in Resources.FindObjectsOfTypeAll<ScriptableObject>())
            {
                if (so == null) continue;
                long n = 0;
                foreach (var f in RefFields(so.GetType())) { object v; try { v = f.GetValue(so); } catch { continue; } n += Walk(v, seen); }
                if (n > (1 << 20)) { sizes.Add(("so." + so.GetType().Name + "." + so.name, n)); RallyLog.Info($"mem: census root so.{so.GetType().Name}.{so.name} {n >> 20}MB"); }
            }
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                string an = asm.GetName().Name;
                bool other = !statics && (an == "mscorlib" || an.StartsWith("System") || an == "UnityEngine.CoreModule" || an == "UnityEngine.UIElementsModule");
                if (!an.StartsWith("Rally") && !other) continue;
                System.Type[] types; try { types = asm.GetTypes(); } catch { continue; }
                foreach (var t in types)
                {
                    if (t.ContainsGenericParameters) continue;
                    foreach (var f in t.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                    {
                        if (f.IsLiteral) continue;
                        object v; try { v = f.GetValue(null); } catch { continue; }
                        long n = Walk(v, seen, other ? 5000000 : 40000000);
                        if (n > (1 << 20)) { sizes.Add((t.Name + "." + f.Name, n)); if (other || n > (8 << 20)) RallyLog.Info($"mem: census root static {an}:{t.Name}.{f.Name} {n >> 20}MB"); }
                    }
                }
            }
            RallyLog.Info("mem: census types " + string.Join(" ", byType.OrderByDescending(x => x.Value).Take(30).Select(x => $"{x.Key}:{x.Value >> 20}MB")));
            byType = null;
            RallyLog.Info("mem: census " + string.Join(" ", sizes.Where(x => x.Item2 > (2 << 20)).OrderByDescending(x => x.Item2).Take(25).Select(x => $"{x.Item1}:{x.Item2 >> 20}MB")));
            foreach (var big in sizes.Where(x => x.Item1.StartsWith("gc.")).OrderByDescending(x => x.Item2).Take(4).ToList())
            {
                var obj = typeof(GameController).GetField(big.Item1.Substring(3), BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)?.GetValue(this);
                if (obj == null || obj is System.Collections.ICollection || obj is System.Delegate) continue;
                var inner = new HashSet<object>(RefEq.Instance);
                foreach (var f in RefFields(obj.GetType()))
                {
                    byType = new Dictionary<string, long>();
                    long n = Walk(f.GetValue(obj), inner);
                    if (n > (4 << 20)) RallyLog.Info($"mem: census {big.Item1}.{f.Name} {n >> 20}MB: " + string.Join(" ", byType.OrderByDescending(x => x.Value).Take(12).Select(x => $"{x.Key}:{x.Value >> 20}MB")));
                }
                byType = null;
            }
        }

        /// <summary><c>&amp;memlog=parts</c>: what the game's own stores hold, in this order (a thing two of them hold counts for the first).</summary>
        void CensusParts()
        {
            var seen = new HashSet<object>(RefEq.Instance);
            if (roads != null) Walk(roads, seen);
            foreach (var name in new[] { "bundle", "roadRegions", "overlays", "results", "activeOverlay", "signs", "lights", "trafficSignals", "sights", "shops", "sports", "scenery", "verges", "boats", "ships", "birds", "roadGround", "world", "fetch", "cache" })
            {
                var f = typeof(GameController).GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (f == null) { RallyLog.Info($"mem: parts {name}: no such field"); continue; }
                byType = new Dictionary<string, long>();
                long n = Walk(f.GetValue(this), seen);
                RallyLog.Info($"mem: parts {name} {n / 1048576.0:0.0} MB: " + string.Join(" ", byType.OrderByDescending(x => x.Value).Take(10).Select(x => $"{x.Key}:{x.Value / 1048576.0:0.0}")));
            }
            byType = null;
        }

        /// <summary>Managed bytes per field summed over <paramref name="objs"/> (each object counted once, first field wins), with the top types of each.</summary>
        void CensusFields(string label, IEnumerable<object> objs)
        {
            var seen = new HashSet<object>(RefEq.Instance);
            var per = new Dictionary<string, long>(); var types = new Dictionary<string, Dictionary<string, long>>();
            long total = 0;
            foreach (var o in objs)
                foreach (var f in RefFields(o.GetType()))
                {
                    byType = types.TryGetValue(f.Name, out var bt) ? bt : types[f.Name] = new Dictionary<string, long>();
                    object v; try { v = f.GetValue(o); } catch { continue; }
                    long n = Walk(v, seen);
                    per.TryGetValue(f.Name, out long p); per[f.Name] = p + n; total += n;
                }
            byType = null;
            RallyLog.Info($"mem: census fields {label} {total >> 20}MB: " + string.Join(" ", per.Where(x => x.Value > (1 << 19)).OrderByDescending(x => x.Value).Select(x =>
                $"{x.Key}:{x.Value / 1048576.0:0.0}MB({string.Join(",", types[x.Key].OrderByDescending(t => t.Value).Take(4).Select(t => $"{t.Key}:{t.Value / 1048576.0:0.0}"))})")));
        }

        sealed class RefEq : IEqualityComparer<object>
        {
            public static readonly RefEq Instance = new RefEq();
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
        }

        static readonly Dictionary<System.Type, FieldInfo[]> refFields = new Dictionary<System.Type, FieldInfo[]>();
        static FieldInfo[] RefFields(System.Type t)
        {
            if (refFields.TryGetValue(t, out var r)) return r;
            var all = new List<FieldInfo>();
            for (var b = t; b != null && b != typeof(object); b = b.BaseType)
                foreach (var f in b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!f.FieldType.IsPrimitive && !f.FieldType.IsEnum && !f.FieldType.IsPointer) all.Add(f);
            return refFields[t] = all.ToArray();
        }

        static int FieldCount(System.Type t) { int n = 0; for (var b = t; b != null && b != typeof(object); b = b.BaseType) n += b.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Length; return n; }

        static Dictionary<string, long> byType;

        static void AddType(System.Type t, long n) { if (byType == null) return; var k = t.IsGenericType ? t.Name + "<" + string.Join(",", t.GetGenericArguments().Select(a => a.Name)) + ">" : t.Name; byType.TryGetValue(k, out long v); byType[k] = v + n; }

        static long Walk(object root, HashSet<object> seen, int cap = 40000000)
        {
            long total = 0; int visited = 0;
            var stack = new Stack<object>();
            if (root != null) stack.Push(root);
            while (stack.Count > 0)
            {
                var o = stack.Pop();
                if (++visited > cap) { RallyLog.Info("mem: census root cut at 4 M objects"); break; }
                if (o == null || o is UnityEngine.Object || o is System.Reflection.MemberInfo || o is GameController) continue;
                if (o is System.Delegate dl)
                {
                    // Closures and callbacks: their targets (not the game itself, a root of its own), each once.
                    if (!seen.Add(o)) continue;
                    var list = dl.GetInvocationList();
                    foreach (var d1 in list) if (d1.Target != null && !(d1.Target is GameController)) stack.Push(d1.Target);
                    total += 64; continue;
                }
                var t = o.GetType();
                if (!t.IsValueType && !seen.Add(o)) continue;
                if (o is string str) { total += 20 + 2L * str.Length; AddType(t, 20 + 2L * str.Length); continue; }
                if (o is System.Array arr)
                {
                    var et = t.GetElementType();
                    if (et.IsPrimitive || et.IsEnum) { long n = 24 + (long)arr.Length * System.Runtime.InteropServices.Marshal.SizeOf(et.IsEnum ? System.Enum.GetUnderlyingType(et) : et); total += n; AddType(t, n); continue; }
                    if (et.IsValueType)
                    {
                        int es; try { es = Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf(et); } catch { es = 16; }
                        total += 24 + (long)arr.Length * es; AddType(t, 24 + (long)arr.Length * es);
                        if (RefFields(et).Length > 0 && !et.IsPrimitive) for (int i = 0; i < arr.Length; i++) stack.Push(arr.GetValue(i));
                        continue;
                    }
                    total += 24 + (long)arr.Length * 8; AddType(t, 24 + (long)arr.Length * 8);
                    foreach (var e in arr) if (e != null) stack.Push(e);
                    continue;
                }
                if (!t.IsValueType) { total += 16 + 8L * FieldCount(t); AddType(t, 16 + 8L * FieldCount(t)); }
                foreach (var f in RefFields(t))
                {
                    object v; try { v = f.GetValue(o); } catch { continue; }
                    if (v != null && !(v is System.Reflection.Pointer)) stack.Push(v);
                }
            }
            return total;
        }

        // ---- &memlog=heap: every 30 s what the collector itself holds alive, by type (2026-12-27: the walk over fields above found only half of it) ----

        delegate void HeapProc(System.IntPtr obj, uint bytes, System.IntPtr data);
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] static extern void GC_enumerate_reachable_objects_inner(HeapProc proc, System.IntPtr data);
#else
        static void GC_enumerate_reachable_objects_inner(HeapProc proc, System.IntPtr data) { }
#endif
        /// <summary>Class pointer → objects and bytes (open addressing; nothing may be allocated while the collector walks).</summary>
        static readonly int[] heapClass = new int[1 << 14], heapCount = new int[1 << 14]; static readonly long[] heapBytes = new long[1 << 14];
        static readonly long[] heapBySize = new long[24];
        /// <summary>The arrays over 128 kB: class and bytes.</summary>
        static readonly int[] bigClass = new int[1024]; static readonly uint[] bigBytes = new uint[1024]; static int bigs;

        [AOT.MonoPInvokeCallback(typeof(HeapProc))]
        static void HeapObject(System.IntPtr obj, uint bytes, System.IntPtr data)
        {
            int k = System.Runtime.InteropServices.Marshal.ReadInt32(obj), n = (int)((uint)k * 2654435761u >> 18);
            while (heapClass[n] != k && heapClass[n] != 0) n = n + 1 & (1 << 14) - 1;
            heapClass[n] = k; heapCount[n]++; heapBytes[n] += bytes;
            int b = 0; while (1u << b < bytes) b++; heapBySize[b] += bytes;
            if (bytes > 1 << 17 && bigs < bigClass.Length) { bigClass[bigs] = k; bigBytes[bigs++] = bytes; }
        }

        static string HeapName(int k)
        {
            try
            {
                if (k < 4096 || (k & 3) != 0 || k > WebHeap.UsedMB << 20) return "raw";
                int p = System.Runtime.InteropServices.Marshal.ReadInt32(new System.IntPtr(k + 8));
                if (p < 1024 || p > WebHeap.UsedMB << 20) return "raw";
                var t = new System.Text.StringBuilder();
                for (int i = 0; i < 60; i++)
                {
                    byte c = System.Runtime.InteropServices.Marshal.ReadByte(new System.IntPtr(p + i));
                    if (c == 0) break;
                    if (c < 32 || c > 126) return "raw";
                    t.Append((char)c);
                }
                return t.Length == 0 ? "raw" : t.ToString();
            }
            catch (System.Exception) { return "raw"; }
        }

        bool heapAsked;
        void HeapTick()
        {
            if (!heapAsked)
            {
                if (Time.unscaledTime < nextMemLog) return;
                nextMemLog = Time.unscaledTime + 30f; heapAsked = true;
                System.GC.Collect();
                return;
            }
            heapAsked = false;
            System.Array.Clear(heapClass, 0, heapClass.Length); System.Array.Clear(heapCount, 0, heapCount.Length); System.Array.Clear(heapBytes, 0, heapBytes.Length); System.Array.Clear(heapBySize, 0, heapBySize.Length); bigs = 0;
            GC_enumerate_reachable_objects_inner(HeapObject, System.IntPtr.Zero);
            var by = new Dictionary<string, (long b, long n)>(); long all = 0, count = 0;
            var each = new List<(string name, long b, long n)>();
            for (int i = 0; i < heapClass.Length; i++)
            {
                if (heapCount[i] == 0) continue;
                string name = HeapName(heapClass[i]); all += heapBytes[i]; count += heapCount[i];
                if (name == "raw") { by.TryGetValue(name, out var v); by[name] = (v.b + heapBytes[i], v.n + heapCount[i]); }
                else each.Add((name, heapBytes[i], heapCount[i]));
            }
            foreach (var kv in by) each.Add((kv.Key, kv.Value.b, kv.Value.n));
            RallyLog.Info($"mem: alive t {Time.unscaledTime:0}: {all / 1048576.0:0.0} MB in {count} objects; used {Profiler.GetMonoUsedSizeLong() >> 20} of {Profiler.GetMonoHeapSizeLong() >> 20} MB | tiles {world?.Tiles.Count}");
            foreach (var part in each.OrderByDescending(x => x.b).Take(60).Select((x, i) => (x, i)).GroupBy(x => x.i / 15))
                RallyLog.Info("mem: alive " + string.Join(" ", part.Select(x => $"{x.x.name}:{x.x.b / 1048576.0:0.0}/{x.x.n}")));
            RallyLog.Info("mem: alive by size " + string.Join(" ", heapBySize.Select((b, i) => (b, i)).Where(x => x.b > 0).Select(x => $"<={(x.i < 10 ? (1 << x.i) + "" : (1 << x.i - 10) + "k")}:{x.b / 1048576.0:0.0}")));
            RallyLog.Info("mem: alive over 128 kB, kB: " + string.Join(" ", Enumerable.Range(0, bigs).GroupBy(x => HeapName(bigClass[x])).OrderByDescending(g => g.Sum(x => (long)bigBytes[x])).Take(24)
                .Select(g => $"{g.Key}={string.Join(",", g.OrderByDescending(x => bigBytes[x]).Take(16).Select(x => bigBytes[x] >> 10))}")));
        }

        long gcBefore; float gcAsked;
        /// <summary><c>&amp;memlog=gc</c>: every 10 s one whole collection: what was in use, what is live after it, how long that frame took. Shows
        /// how much of the managed heap is garbage the collector has not reached yet.</summary>
        long gcHeap;
        void GcTick()
        {
            // Every frame the heap grew: which sections of that frame allocated how much (a heap that has grown never shrinks).
            long heap = Profiler.GetMonoHeapSizeLong();
            if (FrameProbe.AllocBytes == null) { FrameProbe.AllocBytes = Profiler.GetMonoUsedSizeLong; if (!FrameProbe.Enabled) FrameProbe.Begin(); }
            if (gcHeap > 0 && heap > gcHeap) RallyLog.Info($"mem: heap {gcHeap >> 20} -> {heap >> 20} MB with {Profiler.GetMonoUsedSizeLong() >> 20} in use: " + string.Join(" ", FrameProbe.Allocated.OrderByDescending(kv => kv.Value).Take(8).Select(kv => $"{kv.Key}:{kv.Value / 1048576.0:0.0}")));
            gcHeap = heap; FrameProbe.Allocated.Clear();
            if (gcAsked > 0)
            {
                RallyLog.Info($"mem: gc t {Time.unscaledTime:0} used {gcBefore >> 20} -> live {Profiler.GetMonoUsedSizeLong() >> 20} MB of {Profiler.GetMonoHeapSizeLong() >> 20}, frame {(Time.realtimeSinceStartup - gcAsked) * 1000:0} ms (before it {Time.smoothDeltaTime * 1000:0}) wasm {WebHeap.UsedMB} MB native {Profiler.GetTotalAllocatedMemoryLong() >> 20} MB | {roads?.MemStats()} | tiles {world?.Tiles.Count}");
                gcAsked = 0; return;
            }
            if (Time.unscaledTime < nextMemLog) return;
            nextMemLog = Time.unscaledTime + 10f;
            gcBefore = Profiler.GetMonoUsedSizeLong(); gcAsked = Time.realtimeSinceStartup;
            System.GC.Collect();
        }

        /// <summary>A mesh's vertex and index bytes (its copy in the wasm heap while it is readable).</summary>
        static long Bytes(Mesh m)
        {
            long n = 0;
            for (int s = 0; s < m.vertexBufferCount; s++) n += (long)m.vertexCount * m.GetVertexBufferStride(s);
            for (int s = 0; s < m.subMeshCount; s++) n += (long)m.GetIndexCount(s) * (m.indexFormat == UnityEngine.Rendering.IndexFormat.UInt32 ? 4 : 2);
            return n;
        }

        float nextHouseCheck;
        /// <summary><c>&amp;memlog</c>: every 10 s whether the houses stand on the ground (TileWorld.CheckHouses).</summary>
        void HouseCheckTick()
        {
            if (!memLog || world == null || Time.unscaledTime < nextHouseCheck) return;
            nextHouseCheck = Time.unscaledTime + 10f;
            var c = world.CheckHouses();
            if (c.Houses == 0) return;
            if (c.Hanging > 0 || c.MovedTiles > 0) RallyLog.Warn($"houses check: FAULT {c}"); else RallyLog.Info($"houses check: ok, {c}");
        }

        float nextMade = 60f;

        /// <summary>Every minute with <c>&amp;memlog</c>: what the page made outside the game's memory, by origin, and how much of it the browser has not cleared yet. <c>&amp;memlog=made</c>: these lines alone,
        /// the other measurements make waste of their own.</summary>
        void MadeTick()
        {
            if (!memLog || Time.unscaledTime < nextMade) return;
            nextMade = Time.unscaledTime + 60f;
            foreach (var s in BrowserDom.MadeText(true).Split('\n')) if (s.Length > 0) RallyLog.Info($"made: t {Time.unscaledTime:0} {s}");
        }

        void MemLogTick()
        {
            MadeTick();
            if (memLog && BrowserDom.UrlParams().Contains("memlog=made")) return;
            if (memLog && BrowserDom.UrlParams().Contains("memlog=gc")) { GcTick(); return; }
            if (memLog && BrowserDom.UrlParams().Contains("memlog=heap")) { HeapTick(); return; }
            if (!memLog || Time.unscaledTime < nextMemLog) return;
            // &memlog=alloc: for five minutes, every 10 s, and a collection after each line, so the next one's "mono" is what is really held (the web collects between frames only).
            bool alloc = BrowserDom.UrlParams().Contains("memlog=alloc"); float until = alloc ? 300f : 40f;
            // The first 40 s every 2 s with the managed bytes allocated per FrameProbe section (where the start's heap peak comes from).
            if (Time.unscaledTime < until && FrameProbe.AllocBytes == null) { FrameProbe.AllocBytes = BrowserDom.UrlParams().Contains("memlog=native") ? Profiler.GetTotalAllocatedMemoryLong : Profiler.GetMonoUsedSizeLong;   // &memlog=native: the engine's own memory by section
                if (!FrameProbe.Enabled) FrameProbe.Begin(); }
            if (Time.unscaledTime >= until) FrameProbe.AllocBytes = null;
            if (Time.unscaledTime < until)
            {
                nextMemLog = Time.unscaledTime + (alloc ? 10f : 2f);
                var secs = FrameProbe.Allocated.OrderByDescending(kv => kv.Value).Take(10).Select(kv => $"{kv.Key}:{kv.Value >> 20}MB");
                RallyLog.Info($"mem2: t {Time.unscaledTime:0} native {Profiler.GetTotalAllocatedMemoryLong() >> 20}/{Profiler.GetTotalReservedMemoryLong() >> 20} top {WebHeap.UsedMB} mono {Profiler.GetMonoUsedSizeLong() >> 20}/{Profiler.GetMonoHeapSizeLong() >> 20} MB wasm {BrowserDom.HeapBytes() / 1048576:0} MB gc {System.GC.CollectionCount(0)} | {string.Join(" ", secs)}");
                FrameProbe.Allocated.Clear();
                if (alloc) System.GC.Collect();
                return;
            }
            nextMemLog = Time.unscaledTime + 10f;
            var meshes = Resources.FindObjectsOfTypeAll<Mesh>();
            long verts = 0; foreach (var m in meshes) verts += m.vertexCount;
            var top = meshes.GroupBy(m => System.Text.RegularExpressions.Regex.Replace(m.name ?? "", @"[\d\-_ ]+$", ""))
                .Select(g => (g.Key, n: g.Count(), v: g.Sum(m => (long)m.vertexCount))).OrderByDescending(t => t.v).Take(8)
                .Select(t => $"{t.Key}:{t.n}/{t.v / 1000}k");
            if ((++memTicks == 12 || memTicks == 25) && (BrowserDom.UrlParams().Contains("memlog=census") || BrowserDom.UrlParams().Contains("memlog=parts") || BrowserDom.UrlParams().Contains("memlog=roads") || BrowserDom.UrlParams().Contains("memlog=statics"))) { try { Census(); } catch (System.Exception e) { RallyLog.Warn("mem: census failed: " + e.Message); } }
            var texTop = Resources.FindObjectsOfTypeAll<Texture>().Select(t => (t.name, b: Profiler.GetRuntimeMemorySizeLong(t))).OrderByDescending(t => t.b).Take(8).Select(t => $"{t.name}:{t.b >> 20}MB");
            var meshTop = meshes.GroupBy(m => System.Text.RegularExpressions.Regex.Replace(m.name ?? "", @"[\d\-_ ,()]+$", "")).Select(g => (g.Key, b: g.Sum(m => Profiler.GetRuntimeMemorySizeLong(m)))).OrderByDescending(t => t.b).Take(8).Select(t => $"{t.Key}:{t.b >> 20}MB");
            if (memTicks % 3 == 0)
            {
                string Top(System.Collections.Generic.IEnumerable<(string, long)> x) => string.Join(" ", x.OrderByDescending(t => t.Item2).Take(14).Select(t => $"{t.Item1}:{t.Item2 / 1048576.0:0.0}"));
                var rm = meshes.Where(m => m.isReadable).Select(m => (System.Text.RegularExpressions.Regex.Replace(m.name ?? "", @"[\d\-_ ,()]+$", ""), b: Bytes(m)));
                var rt = Resources.FindObjectsOfTypeAll<Texture2D>().Where(t => t.isReadable).Select(t => (t.name, (long)t.width * t.height * 4));
                RallyLog.Info($"mem: readable meshes {rm.Sum(t => t.b) >> 20} MB: {Top(rm.GroupBy(t => t.Item1).Select(g => (g.Key + "x" + g.Count(), g.Sum(t => t.b))))} | readable textures {rt.Sum(t => t.Item2) >> 20} MB: {Top(rt)} | clips {Resources.FindObjectsOfTypeAll<AudioClip>().Sum(c => (long)c.samples * c.channels * 4) >> 20} MB as PCM | gc {System.GC.CollectionCount(0)} top {WebHeap.UsedMB} MB");
            }
            if (memTicks % 6 == 1) RallyLog.Info("mem: native by type " + string.Join(" ", Resources.FindObjectsOfTypeAll<Object>().GroupBy(o => o.GetType().Name)
                .Select(g => (g.Key, n: g.Count(), b: g.Sum(o => Profiler.GetRuntimeMemorySizeLong(o)))).OrderByDescending(t => t.b).Take(16).Select(t => $"{t.Key}x{t.n}:{t.b / 1048576.0:0.0}"))
                + " | shaders " + string.Join(" ", Resources.FindObjectsOfTypeAll<Shader>().Select(o => (o.name, b: Profiler.GetRuntimeMemorySizeLong(o))).OrderByDescending(t => t.b).Take(12).Select(t => $"{t.name}:{t.b / 1048576.0:0.0}")));
            if (memTicks % 6 == 0) RallyLog.Info("mem: sizes tex " + string.Join(" ", texTop) + " | mesh " + string.Join(" ", meshTop));
            RallyLog.Info($"mem: t {Time.unscaledTime:0} native {Profiler.GetTotalAllocatedMemoryLong() >> 20} MB reserved {Profiler.GetTotalReservedMemoryLong() >> 20} MB mono {Profiler.GetMonoUsedSizeLong() >> 20}/{Profiler.GetMonoHeapSizeLong() >> 20} MB gc {System.GC.GetTotalMemory(false) >> 20} MB wasm {BrowserDom.HeapBytes() / 1048576:0} MB"
                + $" | meshes {meshes.Length} ({verts / 1000}k verts) tex {Resources.FindObjectsOfTypeAll<Texture>().Length} mat {Resources.FindObjectsOfTypeAll<Material>().Length} go {Resources.FindObjectsOfTypeAll<GameObject>().Length}"
                + $" | {roads?.MemStats()} | {roadRegions?.MemStats()} | tiles {world?.Tiles.Count} roadGround {roadGround?.Count}/{roadGround?.HeldCount} | top {string.Join(" ", top)}");
        }
    }
}
