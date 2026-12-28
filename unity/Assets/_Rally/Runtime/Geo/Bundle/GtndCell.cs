using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using Rally.Core;

namespace Rally.Geo
{
    /// <summary>
    /// One GTND cell file of the map-data bundle (bake/gtnd.py is the byte-level spec and the reference reader; JS: src/bundle.js).
    /// The table of layers is read at once; each layer stays deflated until asked for (<see cref="Raw"/>, <see cref="Decode"/>),
    /// so a cell holding 20 NVDB types costs one inflate per type the game actually asks for.
    /// </summary>
    public sealed class GtndCell
    {
        /// <summary>bake/gtnd.py VERSION: 2 (2026-12-08) added the no-height flag, gtype bit 0x80.</summary>
        public const int Version = 2;
        internal const byte NoZ = 0x80;

        readonly byte[] data;
        readonly Dictionary<string, (int offset, int packed, int rawLength)> toc = new Dictionary<string, (int, int, int)>();
        readonly Dictionary<string, Pieces<byte>> raws = new Dictionary<string, Pieces<byte>>();
        readonly Dictionary<string, GtndLayer> layers = new Dictionary<string, GtndLayer>();

        public IEnumerable<string> LayerNames => toc.Keys;
        public bool Has(string layer) => toc.ContainsKey(layer);

        /// <summary>The cell's bytes; throws <see cref="InvalidDataException"/> on a wrong magic or version (gtnd.read_cell).</summary>
        public GtndCell(byte[] bytes)
        {
            data = bytes;
            if (bytes == null || bytes.Length < 8 || bytes[0] != 'G' || bytes[1] != 'T' || bytes[2] != 'N' || bytes[3] != 'D') throw new InvalidDataException("not a GTND cell");
            int version = bytes[4] | bytes[5] << 8, n = bytes[6] | bytes[7] << 8;
            if (version != Version) throw new InvalidDataException($"GTND version {version}, expected {Version}");
            int i = 8;
            var entries = new List<(string name, int raw, int packed)>(n);
            for (int k = 0; k < n; k++)
            {
                int len = bytes[i];
                string name = Encoding.UTF8.GetString(bytes, i + 1, len);
                int raw = BitConverter.ToInt32(bytes, i + 1 + len), packed = BitConverter.ToInt32(bytes, i + 5 + len);
                entries.Add((name, raw, packed));
                i += 1 + len + 8;
            }
            foreach (var e in entries)
            {
                if (i + e.packed > bytes.Length) throw new InvalidDataException($"layer {e.name}: truncated");
                toc[e.name] = (i, e.packed, e.raw);
                i += e.packed;
            }
        }

        /// <summary>Layers smaller than this (bytes, packed) are inflated where they are asked for: the way to the worker and back costs more.</summary>
        const int WorthTheWay = 2048;

        /// <summary>The layer inflated by the web's worker (<see cref="Unpacker"/>) before <see cref="Raw"/> or <see cref="Decode(string, Func{string, IReadOnlyList{object}})"/> asks for it; nothing where there is none.</summary>
        public async System.Threading.Tasks.Task Prepare(string layer)
        {
            if (!Unpacker.On || raws.ContainsKey(layer) || layers.ContainsKey(layer) || !toc.TryGetValue(layer, out var e) || e.packed < WorthTheWay) return;
            var r = await Unpacker.Inflate(data, e.offset, e.packed, e.rawLength);
            if (r != null && !layers.ContainsKey(layer)) raws[layer] = r;
        }

        /// <summary>A layer's raw (inflated) bytes, inflated once.</summary>
        public Pieces<byte> Raw(string layer)
        {
            if (raws.TryGetValue(layer, out var r)) return r;
            if (!toc.TryGetValue(layer, out var e)) return null;
            long t0 = Rally.Core.FrameProbe.Start();
            r = new Pieces<byte>(e.rawLength);
            using (var ms = new MemoryStream(data, e.offset, e.packed, false))
            using (var z = new DeflateStream(ms, CompressionMode.Decompress))
            {
                int got = r.Fill(z.Read);
                if (got != r.Length) throw new InvalidDataException($"layer {layer}: {got} bytes, expected {r.Length}");
            }
            Rally.Core.FrameProbe.Stop("bundle.unpack", t0);
            return raws[layer] = r;
        }

        /// <summary>The layer header's <c>gdict</c>: the global dictionary its attributes need before <see cref="Decode"/>; null when none.</summary>
        public string GdictOf(string layer)
        {
            var raw = Raw(layer);
            return raw == null ? null : GtndLayer.ReadHeader(raw).Str("gdict");
        }

        /// <summary>The decoded layer (once; later calls return the same object), or null when the cell has no such layer.</summary>
        public GtndLayer Decode(string layer, Dictionary<string, object> gdict) => Decode(layer, key => gdict.Arr(key));

        /// <summary><see cref="Decode(string, Dictionary{string, object})"/> with the global dictionary as a key → values lookup (a binary table's, <see cref="GtsdTable"/>).</summary>
        public GtndLayer Decode(string layer, Func<string, IReadOnlyList<object>> gdict)
        {
            if (layers.TryGetValue(layer, out var l)) return l;
            var raw = Raw(layer);
            if (raw == null) return null;
            l = GtndLayer.Decode(layer, raw, gdict);
            raws.Remove(layer);
            return layers[layer] = l;
        }
    }

    /// <summary>
    /// A decoded layer as flat arrays (gtnd.decode_layer, without an object per point): object k has parts
    /// <c>PartStart[k] .. PartStart[k+1]</c>, part p has points <c>PointStart[p] .. PointStart[p+1]</c> in <see cref="X"/>,
    /// <see cref="Y"/>, <see cref="Z"/>. Rings (gtype 2, 4, 5) carry their closing point again, as in decode_layer.
    /// </summary>
    public sealed class GtndLayer
    {
        public const byte Point = 0, LineString = 1, Polygon = 2, MultiLineString = 3, MultiPolygon = 4, Relation = 5;

        public string Name;
        public Dictionary<string, object> Header;
        public string Crs;
        public int Count;
        public long[] Ids;
        public byte[] GTypes;
        public int[] PartStart;
        public byte[] Roles;
        public int[] PointStart;
        public Axis X, Y;
        /// <summary>Heights; null when the layer has none (header zq 0); NaN for the points of an object without heights.</summary>
        public Axis Z;
        /// <summary>Property keys (header.props) and per key one value per object (null: absent), JSON-typed as <see cref="Json"/> parses.</summary>
        public string[] Props;
        public Column[] Attrs;
        /// <summary>Per object its relation groups (side 0 foreldre / 1 barn, NVDB type id, ids), null when none.</summary>
        public List<(byte side, long type, long[] ids)>[] Rels;
        /// <summary>Per object its extra JSON text, null when none.</summary>
        public string[] Extra;
        /// <summary>Per object its bounding box in the layer's CRS.</summary>
        public Axis MinX, MinY, MaxX, MaxY;

        /// <summary>Coordinates as the file has them, whole steps from an origin: four bytes a value for eight, and the same doubles when read
        /// (a city's cell was ~24 MB of arrays, most of it these and the attributes: 2026-12-27, tasks/plan_20261227_phone_memory.md).</summary>
        public sealed class Axis
        {
            /// <summary>Steps that stand for no height (NaN), and for the box of an object without points (+∞ / −∞).</summary>
            public const long None = long.MinValue, Above = long.MaxValue, Below = long.MinValue + 1;
            const int NoneAt = int.MinValue, AboveAt = int.MaxValue, BelowAt = int.MinValue + 1, FarAt = int.MinValue + 2;
            readonly Pieces<int> steps; readonly double origin, q; readonly double[] plain;
            /// <summary>The few steps past what an int holds (one cell of the whole country has some, a wrong coordinate in NVDB).</summary>
            Dictionary<int, long> far;
            public Axis(int count, double origin, double q) { steps = new Pieces<int>(count); this.origin = origin; this.q = q; }
            internal void Set(int i, long n)
            {
                if (n > FarAt && n < AboveAt) steps[i] = (int)n;
                else if (n == None) steps[i] = NoneAt;
                else if (n == Above) steps[i] = AboveAt;
                else if (n == Below) steps[i] = BelowAt;
                else { steps[i] = FarAt; (far ??= new Dictionary<int, long>())[i] = n; }
            }
            internal void Copy(int from, int to) { steps[to] = steps[from]; if (steps[from] == FarAt) far[to] = far[from]; }
            Axis(double[] values) { plain = values; }
            public static implicit operator Axis(double[] values) => values == null ? null : new Axis(values);
            public int Length => plain?.Length ?? steps.Length;
            public double this[int i]
            {
                get
                {
                    if (plain != null) return plain[i];
                    int n = steps[i];
                    if (n > FarAt && n < AboveAt) return origin + n * q;
                    return n == FarAt ? origin + far[i] * q : n == NoneAt ? double.NaN : n == AboveAt ? double.PositiveInfinity : double.NegativeInfinity;
                }
            }
        }

        /// <summary>One attribute's value per object, null where it has none: the file's code per object (one or two bytes, four where it must) and the lists they point into.</summary>
        public sealed class Column
        {
            readonly byte[] b; readonly ushort[] s; readonly int[] n;
            readonly IReadOnlyList<object> global, local; readonly int globals;
            readonly object[] plain;
            public Column(int count, IReadOnlyList<object> global, IReadOnlyList<object> local)
            {
                this.global = global; this.local = local; globals = global?.Count ?? 0;
                int most = globals + (local?.Count ?? 0);
                if (most <= byte.MaxValue) b = new byte[count]; else if (most <= ushort.MaxValue) s = new ushort[count]; else n = new int[count];
            }
            Column(object[] values) { plain = values; }
            public static implicit operator Column(object[] values) => values == null ? null : new Column(values);
            internal void Set(int k, int code)
            {
                if (code < 0 || code > globals + (local?.Count ?? 0)) throw new InvalidDataException("GTND: attribute code past its list");
                if (b != null) b[k] = (byte)code; else if (s != null) s[k] = (ushort)code; else n[k] = code;
            }
            public object this[int k]
            {
                get
                {
                    if (plain != null) return plain[k];
                    int code = b != null ? b[k] : s != null ? s[k] : n[k];
                    return code == 0 ? null : code <= globals ? global[code - 1] : local[code - 1 - globals];
                }
            }
        }

        public static bool Roled(byte gtype) => gtype == Polygon || gtype == MultiPolygon || gtype == Relation;

        struct Reader
        {
            readonly Pieces<byte> b;
            public int I;
            public readonly int End;
            public Reader(Pieces<byte> bytes, int start, int end) { b = bytes; I = start; End = end; }

            public ulong UVar()
            {
                ulong n = 0;
                int shift = 0;
                while (true)
                {
                    if (I >= End) throw new InvalidDataException("GTND: section overrun");
                    byte c = b[I++];
                    n |= (ulong)(c & 0x7F) << shift;
                    if (c < 0x80) return n;
                    shift += 7;
                }
            }

            public long SVar() { ulong n = UVar(); return (long)(n >> 1) ^ -(long)(n & 1); }

            public byte Byte()
            {
                if (I >= End) throw new InvalidDataException("GTND: section overrun");
                return b[I++];
            }
        }

        static Reader[] Sections(Pieces<byte> raw)
        {
            var all = new Reader(raw, 0, raw.Length);
            var secs = new Reader[10];
            for (int s = 0; s < 10; s++)
            {
                int n = checked((int)all.UVar());
                if (all.I + n > raw.Length) throw new InvalidDataException("GTND: section past the layer's end");
                secs[s] = new Reader(raw, all.I, all.I + n);
                all.I += n;
            }
            return secs;
        }

        public static Dictionary<string, object> ReadHeader(Pieces<byte> raw)
        {
            var h = Sections(raw)[0];
            return Json.ParseObject(Encoding.UTF8.GetString(raw.Slice(h.I, h.End - h.I)));
        }

        /// <summary>gtnd.decode_layer: the same ids, coordinates (<c>origin + delta sum × q</c> in doubles), attributes, relations and extra.</summary>
        public static GtndLayer Decode(string name, Pieces<byte> raw, Dictionary<string, object> gdict) => Decode(name, raw, key => gdict.Arr(key));

        /// <summary><see cref="Decode(string, byte[], Dictionary{string, object})"/> with the global dictionary as a key → values lookup.</summary>
        public static GtndLayer Decode(string name, Pieces<byte> raw, Func<string, IReadOnlyList<object>> gdict)
        {
            var secs = Sections(raw);
            var header = Json.ParseObject(Encoding.UTF8.GetString(raw.Slice(secs[0].I, secs[0].End - secs[0].I)));
            double q = header.Num("q"), zq = header.Num("zq", 0);
            var origin = header.Arr("origin");
            double x0 = (double)origin[0], y0 = (double)origin[1];
            int count = (int)header.Num("count", 0);
            // How many parts and points, first: arrays of the right length once, no lists that double and are copied.
            int allParts = 0, allPoints = 0;
            {
                Reader kinds = secs[2], lengths = secs[3];
                for (int k = 0; k < count; k++)
                {
                    bool closed = Roled((byte)(kinds.Byte() & 0x7F));
                    int parts = checked((int)lengths.UVar());
                    for (int p = 0; p < parts; p++)
                    {
                        if (closed) lengths.Byte();
                        int n = checked((int)lengths.UVar());
                        allPoints = checked(allPoints + n + (closed && n > 0 ? 1 : 0));
                    }
                    allParts = checked(allParts + parts);
                }
            }
            var l = new GtndLayer
            {
                Name = name, Header = header, Crs = header.Str("crs"), Count = count,
                Ids = new long[count], GTypes = new byte[count], PartStart = new int[count + 1],
                Rels = new List<(byte, long, long[])>[count], Extra = new string[count],
                Roles = new byte[allParts], PointStart = new int[allParts + 1],
                X = new Axis(allPoints, x0, q), Y = new Axis(allPoints, y0, q), Z = zq != 0 ? new Axis(allPoints, 0, zq) : null,
                MinX = new Axis(count, x0, q), MinY = new Axis(count, y0, q), MaxX = new Axis(count, x0, q), MaxY = new Axis(count, y0, q),
            };
            Axis xs = l.X, ys = l.Y, zs = l.Z;
            int part = 0, at = 0;
            long pid = 0, px = 0, py = 0, pz = 0;
            for (int k = 0; k < count; k++)
            {
                pid += secs[1].SVar();
                l.Ids[k] = pid;
                byte gbyte = secs[2].Byte();
                byte gtype = (byte)(gbyte & 0x7F);
                bool flat = (gbyte & GtndCell.NoZ) != 0;   // a 2-D NVDB geometry: no heights stored; NaN in Z, no "Z" in its WKT
                l.GTypes[k] = gtype;
                bool roled = Roled(gtype);
                l.PartStart[k] = part;
                long minX = Axis.Above, minY = Axis.Above, maxX = Axis.Below, maxY = Axis.Below;
                int parts = checked((int)secs[3].UVar());
                for (int p = 0; p < parts; p++)
                {
                    l.Roles[part] = roled ? secs[3].Byte() : (byte)0;
                    int n = checked((int)secs[3].UVar());
                    int first = at;
                    for (int i = 0; i < n; i++)
                    {
                        px += secs[4].SVar();
                        py += secs[5].SVar();
                        xs.Set(at, px); ys.Set(at, py);
                        if (zs != null) { if (flat) zs.Set(at, Axis.None); else { pz += secs[6].SVar(); zs.Set(at, pz); } }
                        at++;
                        if (px < minX) minX = px; if (px > maxX) maxX = px;
                        if (py < minY) minY = py; if (py > maxY) maxY = py;
                    }
                    if (roled && n > 0) { xs.Copy(first, at); ys.Copy(first, at); zs?.Copy(first, at); at++; }
                    l.PointStart[++part] = at;
                }
                l.MinX.Set(k, minX); l.MinY.Set(k, minY); l.MaxX.Set(k, maxX); l.MaxY.Set(k, maxY);
                int groups = checked((int)secs[8].UVar());
                if (groups > 0)
                {
                    var rels = new List<(byte, long, long[])>(groups);
                    for (int g = 0; g < groups; g++)
                    {
                        byte side = secs[8].Byte();
                        long type = (long)secs[8].UVar();
                        var ids = new long[checked((int)secs[8].UVar())];
                        for (int i = 0; i < ids.Length; i++) ids[i] = pid + secs[8].SVar();
                        rels.Add((side, type, ids));
                    }
                    l.Rels[k] = rels;
                }
                int e = checked((int)secs[9].UVar());
                if (e > 0)
                {
                    if (secs[9].I + e > secs[9].End) throw new InvalidDataException("GTND: extra past its section");
                    l.Extra[k] = Encoding.UTF8.GetString(raw.Slice(secs[9].I, e));
                    secs[9].I += e;
                }
            }
            l.PartStart[count] = part;
            var props = header.Arr("props") ?? new List<object>();
            var local = header.Obj("local");
            l.Props = new string[props.Count];
            l.Attrs = new Column[props.Count];
            for (int c = 0; c < props.Count; c++)
            {
                string key = (string)props[c];
                l.Props[c] = key;
                var col = l.Attrs[c] = new Column(count, gdict?.Invoke(key), local.Arr(key));
                for (int k = 0; k < count; k++) col.Set(k, checked((int)secs[7].UVar()));
            }
            return l;
        }

        public int PartCount(int k) => PartStart[k + 1] - PartStart[k];

        /// <summary>Does object <paramref name="k"/>'s bounding box meet the box (edges included)?</summary>
        public bool Meets(int k, double minX, double minY, double maxX, double maxY)
            => MinX[k] <= maxX && MaxX[k] >= minX && MinY[k] <= maxY && MaxY[k] >= minY;
    }
}
