using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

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
        readonly Dictionary<string, byte[]> raws = new Dictionary<string, byte[]>();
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
        public byte[] Raw(string layer)
        {
            if (raws.TryGetValue(layer, out var r)) return r;
            if (!toc.TryGetValue(layer, out var e)) return null;
            r = new byte[e.rawLength];
            using (var ms = new MemoryStream(data, e.offset, e.packed, false))
            using (var z = new DeflateStream(ms, CompressionMode.Decompress))
            {
                int got = 0;
                while (got < r.Length) { int k = z.Read(r, got, r.Length - got); if (k <= 0) break; got += k; }
                if (got != r.Length) throw new InvalidDataException($"layer {layer}: {got} bytes, expected {r.Length}");
            }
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
        public double[] X, Y;
        /// <summary>Heights; null when the layer has none (header zq 0); NaN for the points of an object without heights.</summary>
        public double[] Z;
        /// <summary>Property keys (header.props) and per key one value per object (null: absent), JSON-typed as <see cref="Json"/> parses.</summary>
        public string[] Props;
        public object[][] Attrs;
        /// <summary>Per object its relation groups (side 0 foreldre / 1 barn, NVDB type id, ids), null when none.</summary>
        public List<(byte side, long type, long[] ids)>[] Rels;
        /// <summary>Per object its extra JSON text, null when none.</summary>
        public string[] Extra;
        /// <summary>Per object its bounding box in the layer's CRS.</summary>
        public double[] MinX, MinY, MaxX, MaxY;

        public static bool Roled(byte gtype) => gtype == Polygon || gtype == MultiPolygon || gtype == Relation;

        struct Reader
        {
            readonly byte[] b;
            public int I;
            public readonly int End;
            public Reader(byte[] bytes, int start, int end) { b = bytes; I = start; End = end; }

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

        static Reader[] Sections(byte[] raw)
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

        public static Dictionary<string, object> ReadHeader(byte[] raw)
        {
            var h = Sections(raw)[0];
            return Json.ParseObject(Encoding.UTF8.GetString(raw, h.I, h.End - h.I));
        }

        /// <summary>gtnd.decode_layer: the same ids, coordinates (<c>origin + delta sum × q</c> in doubles), attributes, relations and extra.</summary>
        public static GtndLayer Decode(string name, byte[] raw, Dictionary<string, object> gdict) => Decode(name, raw, key => gdict.Arr(key));

        /// <summary><see cref="Decode(string, byte[], Dictionary{string, object})"/> with the global dictionary as a key → values lookup.</summary>
        public static GtndLayer Decode(string name, byte[] raw, Func<string, IReadOnlyList<object>> gdict)
        {
            var secs = Sections(raw);
            var header = Json.ParseObject(Encoding.UTF8.GetString(raw, secs[0].I, secs[0].End - secs[0].I));
            double q = header.Num("q"), zq = header.Num("zq", 0);
            var origin = header.Arr("origin");
            double x0 = (double)origin[0], y0 = (double)origin[1];
            int count = (int)header.Num("count", 0);
            var l = new GtndLayer
            {
                Name = name, Header = header, Crs = header.Str("crs"), Count = count,
                Ids = new long[count], GTypes = new byte[count], PartStart = new int[count + 1],
                Rels = new List<(byte, long, long[])>[count], Extra = new string[count],
                MinX = new double[count], MinY = new double[count], MaxX = new double[count], MaxY = new double[count],
            };
            var roles = new List<byte>();
            var pointStart = new List<int> { 0 };
            var xs = new List<double>(); var ys = new List<double>(); var zs = zq != 0 ? new List<double>() : null;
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
                l.PartStart[k] = roles.Count;
                double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
                int parts = checked((int)secs[3].UVar());
                for (int p = 0; p < parts; p++)
                {
                    roles.Add(roled ? secs[3].Byte() : (byte)0);
                    int n = checked((int)secs[3].UVar());
                    int first = xs.Count;
                    for (int i = 0; i < n; i++)
                    {
                        px += secs[4].SVar();
                        py += secs[5].SVar();
                        double x = x0 + px * q, y = y0 + py * q;
                        xs.Add(x); ys.Add(y);
                        if (zs != null) { if (flat) zs.Add(double.NaN); else { pz += secs[6].SVar(); zs.Add(pz * zq); } }
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
                    if (roled && n > 0) { xs.Add(xs[first]); ys.Add(ys[first]); zs?.Add(zs[first]); }
                    pointStart.Add(xs.Count);
                }
                l.MinX[k] = minX; l.MinY[k] = minY; l.MaxX[k] = maxX; l.MaxY[k] = maxY;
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
                    l.Extra[k] = Encoding.UTF8.GetString(raw, secs[9].I, e);
                    secs[9].I += e;
                }
            }
            l.PartStart[count] = roles.Count;
            l.Roles = roles.ToArray();
            l.PointStart = pointStart.ToArray();
            l.X = xs.ToArray(); l.Y = ys.ToArray(); l.Z = zs?.ToArray();
            var props = header.Arr("props") ?? new List<object>();
            var local = header.Obj("local");
            l.Props = new string[props.Count];
            l.Attrs = new object[props.Count][];
            for (int c = 0; c < props.Count; c++)
            {
                string key = (string)props[c];
                l.Props[c] = key;
                var g = gdict?.Invoke(key);
                var loc = local.Arr(key);
                int gn = g?.Count ?? 0;
                var col = l.Attrs[c] = new object[count];
                for (int k = 0; k < count; k++)
                {
                    int code = checked((int)secs[7].UVar());
                    if (code == 0) continue;
                    col[k] = code <= gn ? g[code - 1] : loc[code - 1 - gn];
                }
            }
            return l;
        }

        public int PartCount(int k) => PartStart[k + 1] - PartStart[k];

        /// <summary>Does object <paramref name="k"/>'s bounding box meet the box (edges included)?</summary>
        public bool Meets(int k, double minX, double minY, double maxX, double maxY)
            => MinX[k] <= maxX && MaxX[k] >= minX && MinY[k] <= maxY && MaxY[k] >= minY;
    }
}
