using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace Rally.Geo
{
    /// <summary>
    /// A binary dictionary table of the bundle (dict/&lt;table&gt;.gtsd, bake/gtnd.py encode_table, 2026-12-17): the global
    /// dictionaries of a group's layers in one file, instead of one JSON file each. Values are decoded on first use only and
    /// kept, so a start holds the strings the cells really use, not a parsed tree of every value of Norway.
    /// The values are those of dict/&lt;name&gt;.json, as Json.Parse gives them: string, double, bool or null.
    /// </summary>
    public sealed class GtsdTable
    {
        public const int Version = 1;
        static readonly byte[] Magic = { (byte)'G', (byte)'T', (byte)'S', (byte)'D' };

        readonly Dictionary<string, Dictionary<string, Values>> dicts = new Dictionary<string, Dictionary<string, Values>>();

        public GtsdTable(byte[] file)
        {
            var body = Inflate(file, Magic, Version, "GTSD");
            int i = 0;
            int n = (int)UVar(body, ref i);
            for (int d = 0; d < n; d++)
            {
                string name = Str(body, ref i);
                var keys = dicts[name] = new Dictionary<string, Values>();
                int kn = (int)UVar(body, ref i);
                for (int k = 0; k < kn; k++)
                {
                    string key = Str(body, ref i);
                    int count = (int)UVar(body, ref i), length = (int)UVar(body, ref i);
                    if (i + length > body.Length) throw new InvalidDataException($"GTSD {name}.{key}: values past the end");
                    keys[key] = new Values(body, i, count);
                    i += length;
                }
            }
        }

        /// <summary>The table's dictionaries by name.</summary>
        public IEnumerable<string> Names => dicts.Keys;

        /// <summary>Dictionary <paramref name="name"/> as a key → values lookup (null for a key it lacks); null when the table lacks it.</summary>
        public Func<string, IReadOnlyList<object>> Dict(string name)
        {
            if (!dicts.TryGetValue(name, out var keys)) return null;
            return key => key != null && keys.TryGetValue(key, out var v) ? v : null;
        }

        /// <summary>One key's values, decoded on first access each.</summary>
        sealed class Values : IReadOnlyList<object>
        {
            readonly byte[] body;
            readonly int start;
            int[] offsets;
            object[] cache;
            public int Count { get; }

            public Values(byte[] body, int start, int count) { this.body = body; this.start = start; Count = count; }

            public object this[int index]
            {
                get
                {
                    if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                    if (offsets == null) Index();
                    var c = cache[index];
                    if (c != null) return c;
                    int i = offsets[index];
                    return cache[index] = Read(body, ref i);   // null stays null (decoded again: cheap)
                }
            }

            void Index()
            {
                var o = new int[Count];
                int i = start;
                for (int k = 0; k < Count; k++) { o[k] = i; Skip(body, ref i); }
                cache = new object[Count];
                offsets = o;
            }

            public IEnumerator<object> GetEnumerator() { for (int k = 0; k < Count; k++) yield return this[k]; }
            IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
        }

        /// <summary>A value ending in a 0 byte: UTF-8 text (6 in front when it starts with a byte below 7), 2 + a number's JSON text, 3 true, 4 false, 5 null.</summary>
        static object Read(byte[] b, ref int i)
        {
            int start = i;
            Skip(b, ref i);
            int end = i - 1;
            switch (end > start ? b[start] : 0x20)
            {
                case 2: return double.Parse(Encoding.ASCII.GetString(b, start + 1, end - start - 1), NumberStyles.Float, CultureInfo.InvariantCulture);
                case 3: return true;
                case 4: return false;
                case 5: return null;
                case 6: return Encoding.UTF8.GetString(b, start + 1, end - start - 1);
                default: return Encoding.UTF8.GetString(b, start, end - start);
            }
        }

        static void Skip(byte[] b, ref int i)
        {
            int z = Array.IndexOf(b, (byte)0, i);
            if (z < 0) throw new InvalidDataException("GTSD: a value without its end");
            i = z + 1;
        }

        internal static ulong UVar(byte[] b, ref int i)
        {
            ulong n = 0;
            for (int shift = 0; ; shift += 7)
            {
                byte c = b[i++];
                n |= (ulong)(c & 0x7F) << shift;
                if (c < 0x80) return n;
            }
        }

        internal static long SVar(byte[] b, ref int i) { long n = (long)UVar(b, ref i); return (n >> 1) ^ -(n & 1); }

        internal static string Str(byte[] b, ref int i)
        {
            int n = (int)UVar(b, ref i);
            var s = Encoding.UTF8.GetString(b, i, n);
            i += n;
            return s;
        }

        /// <summary>magic | u16 version | u32 raw length | deflate-raw: the raw bytes.</summary>
        internal static byte[] Inflate(byte[] file, byte[] magic, int version, string what)
        {
            if (file.Length < 10 || file[0] != magic[0] || file[1] != magic[1] || file[2] != magic[2] || file[3] != magic[3])
                throw new InvalidDataException($"not {what}");
            int v = file[4] | file[5] << 8;
            if (v != version) throw new InvalidDataException($"{what} version {v}, expected {version}");
            int n = file[6] | file[7] << 8 | file[8] << 16 | file[9] << 24;
            var r = new byte[n];
            using (var ms = new MemoryStream(file, 10, file.Length - 10))
            using (var z = new DeflateStream(ms, CompressionMode.Decompress))
            {
                int got = 0;
                while (got < n) { int k = z.Read(r, got, n - got); if (k <= 0) break; got += k; }
                if (got != n) throw new InvalidDataException($"{what}: {got} bytes, expected {n}");
            }
            return r;
        }
    }

    /// <summary>
    /// The bundle's manifest.bin (bake/gtnd.py encode_manifest, 2026-12-17): manifest.json's content with "covered" and the cell lists
    /// as bitsets over one sorted key list (4 KB instead of 280 KB). <see cref="Decode"/> gives the same object tree Json.ParseObject gives for manifest.json, without its text.
    /// </summary>
    public static class ManifestBin
    {
        public const int Version = 1;
        static readonly byte[] Magic = { (byte)'G', (byte)'T', (byte)'M', (byte)'F' };

        public static Dictionary<string, object> Decode(byte[] file)
        {
            var b = GtsdTable.Inflate(file, Magic, Version, "GTMF");
            int i = 0;
            var m = Json.ParseObject(GtsdTable.Str(b, ref i));
            int n = (int)GtsdTable.UVar(b, ref i);
            var keys = new string[n];   // every covered cell and every cell / tile key of a group, row by row
            long ci = 0, cj = 0;
            for (int k = 0; k < n; k++)
            {
                ci += GtsdTable.SVar(b, ref i);
                cj += GtsdTable.SVar(b, ref i);
                keys[k] = BundleSource.CellKey(ci, cj);
            }
            m["covered"] = Bits(b, ref i, keys);
            var groups = m.Obj("groups");
            foreach (var go in m.Arr("order") ?? new List<object>())
            {
                if (!(go is string g) || !(groups?.Obj(g) is Dictionary<string, object> grp)) throw new InvalidDataException($"GTMF: group {go} not in the header");
                if ((int)grp.Num("keys", -1) == 0) grp["cells"] = Bits(b, ref i, keys);
                else
                {
                    int kn = (int)GtsdTable.UVar(b, ref i);
                    var cells = new List<object>(kn);
                    for (int k = 0; k < kn; k++) cells.Add(GtsdTable.Str(b, ref i));
                    grp["cells"] = cells;
                }
            }
            return m;
        }

        /// <summary>The keys whose bit is set in the bitset at <paramref name="i"/> (bit k of byte k >> 3).</summary>
        static List<object> Bits(byte[] b, ref int i, string[] keys)
        {
            var list = new List<object>();
            for (int k = 0; k < keys.Length; k++) if ((b[i + (k >> 3)] >> (k & 7) & 1) != 0) list.Add(keys[k]);
            i += (keys.Length + 7) >> 3;
            return list;
        }
    }
}
