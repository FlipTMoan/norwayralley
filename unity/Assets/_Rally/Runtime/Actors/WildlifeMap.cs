using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Rally.Actors
{
    /// <summary>
    /// The official wildlife areas of the map-data bundle (bake/bake_wildlife.py, <c>data/wildlife/areas.gtwa</c>, manifest group
    /// "wildlife"): named layers of lat/lon polygon pieces — the reindeer herding area (tag = the herding area's letter U–Z, or T for
    /// tame-reindeer herding outside the Sámi area), the five seasonal pastures, the 24 wild reindeer areas, the bear management
    /// areas and their roaming fringe, the wolf zone. The bake cuts every polygon into 0.5° × 1° pieces, so a point is tested
    /// against the few pieces of its grid cell (<see cref="Index"/>), each with a few dozen corners.
    /// Format: "GTWA", u16 version 1, then deflate-raw: uvarint length + JSON header, uvarint layer count; per layer uvarint name
    /// length, name, uvarint piece count; per piece u8 tag, uvarint ring count; per ring uvarint point count, then (lat, lon) as
    /// zigzag varint deltas in 1e-4° from the piece's previous point.
    /// </summary>
    public sealed class WildlifeMap
    {
        public const int Version = 1;
        /// <summary>The largest file read (the 2026-12-11 bake is ~0.3 MB); anything bigger is not a wildlife file.</summary>
        public const int MaxBytes = 4 << 20;
        const double Q = 1e-4, Cell = 0.25;

        sealed class Piece
        {
            public byte Tag;
            public int Index;   // in the layer, the file's order
            public double MinLat, MinLon, MaxLat, MaxLon;
            public int[][] Rings;   // lat, lon, lat, lon, ... in steps of Q as the file has them (half the bytes of doubles, 2026-12-27), without the closing point
        }

        sealed class Layer
        {
            public readonly List<Piece> Pieces = new List<Piece>();
            public readonly Dictionary<long, List<Piece>> Index = new Dictionary<long, List<Piece>>();
        }

        readonly Dictionary<string, Layer> layers = new Dictionary<string, Layer>();
        readonly Dictionary<string, string[]> pieceNames = new Dictionary<string, string[]>();

        /// <summary>The file's JSON header (names of the wild reindeer areas, sources, tolerance), as text.</summary>
        public string Header { get; private set; }
        public int Bytes { get; private set; }

        public bool Has(string layer) => layers.ContainsKey(layer);
        public int PieceCount(string layer) => layers.TryGetValue(layer, out var l) ? l.Pieces.Count : 0;

        /// <summary>Reads a file; throws <see cref="InvalidDataException"/> on a wrong magic, version, size or a truncated body.</summary>
        public static WildlifeMap Parse(byte[] bytes)
        {
            if (bytes == null || bytes.Length < 6) throw new InvalidDataException("wildlife: too short");
            if (bytes.Length > MaxBytes) throw new InvalidDataException($"wildlife: {bytes.Length} bytes, more than {MaxBytes}");
            if (bytes[0] != 'G' || bytes[1] != 'T' || bytes[2] != 'W' || bytes[3] != 'A') throw new InvalidDataException("wildlife: not GTWA");
            int version = bytes[4] | bytes[5] << 8;
            if (version != Version) throw new InvalidDataException($"wildlife: version {version}, expected {Version}");
            byte[] body;
            using (var src = new MemoryStream(bytes, 6, bytes.Length - 6))
            using (var z = new DeflateStream(src, CompressionMode.Decompress))
            using (var dst = new MemoryStream())
            {
                z.CopyTo(dst);
                body = dst.ToArray();
            }
            var map = new WildlifeMap { Bytes = bytes.Length };
            int at = 0;
            int hl = (int)UVar(body, ref at);
            Check(body, at, hl);
            map.Header = Encoding.UTF8.GetString(body, at, hl);
            at += hl;
            int nl = (int)UVar(body, ref at);
            for (int l = 0; l < nl; l++)
            {
                int nameLen = (int)UVar(body, ref at);
                Check(body, at, nameLen);
                string name = Encoding.ASCII.GetString(body, at, nameLen);
                at += nameLen;
                var layer = new Layer();
                int np = (int)UVar(body, ref at);
                for (int p = 0; p < np; p++)
                {
                    Check(body, at, 1);
                    var piece = new Piece { Tag = body[at++], Index = p, MinLat = double.MaxValue, MinLon = double.MaxValue, MaxLat = double.MinValue, MaxLon = double.MinValue };
                    int nr = (int)UVar(body, ref at);
                    piece.Rings = new int[nr][];
                    long lat = 0, lon = 0;
                    for (int r = 0; r < nr; r++)
                    {
                        int n = (int)UVar(body, ref at);
                        if (n < 0 || n > body.Length) throw new InvalidDataException("wildlife: bad ring");
                        var ring = new int[n * 2];
                        for (int k = 0; k < n; k++)
                        {
                            lat += ZVar(body, ref at); lon += ZVar(body, ref at);
                            double la = lat * Q, lo = lon * Q;
                            ring[2 * k] = checked((int)lat); ring[2 * k + 1] = checked((int)lon);
                            piece.MinLat = Math.Min(piece.MinLat, la); piece.MaxLat = Math.Max(piece.MaxLat, la);
                            piece.MinLon = Math.Min(piece.MinLon, lo); piece.MaxLon = Math.Max(piece.MaxLon, lo);
                        }
                        piece.Rings[r] = ring;
                    }
                    layer.Pieces.Add(piece);
                    for (long i = Key(piece.MinLat); i <= Key(piece.MaxLat); i++)
                        for (long j = Key(piece.MinLon); j <= Key(piece.MaxLon); j++)
                        {
                            long key = i * 100000 + j;
                            if (!layer.Index.TryGetValue(key, out var list)) layer.Index[key] = list = new List<Piece>();
                            list.Add(piece);
                        }
                }
                map.layers[name] = layer;
            }
            return map;
        }

        static long Key(double deg) => (long)Math.Floor(deg / Cell);

        /// <summary>True when (lat, lon) is inside the layer; <paramref name="tag"/> is the piece's tag (0 when outside or no such layer).</summary>
        public bool Contains(string layer, double lat, double lon, out byte tag) => Contains(layer, lat, lon, out tag, out _);

        /// <summary>
        /// The name of every piece of a layer, in the file's order (the header's names["protected"] / names["protected_piece"], read by
        /// the caller: this assembly has no JSON reader).
        /// </summary>
        public void SetPieceNames(string layer, string[] names) => pieceNames[layer] = names;

        /// <summary>The name of the first piece of the layer that holds (lat, lon), null when outside or unnamed.</summary>
        public string NameAt(string layer, double lat, double lon)
            => Contains(layer, lat, lon, out _, out int i) && pieceNames.TryGetValue(layer, out var n) && n != null && i < n.Length ? n[i] : null;

        /// <summary>As <see cref="Contains(string, double, double, out byte)"/>; <paramref name="piece"/> is the first holding piece's index (−1 outside).</summary>
        public bool Contains(string layer, double lat, double lon, out byte tag, out int piece)
        {
            tag = 0; piece = -1;
            if (!layers.TryGetValue(layer, out var l) || !l.Index.TryGetValue(Key(lat) * 100000 + Key(lon), out var list)) return false;
            foreach (var p in list)
            {
                if (lat < p.MinLat || lat > p.MaxLat || lon < p.MinLon || lon > p.MaxLon) continue;
                bool inside = false;
                foreach (var ring in p.Rings)
                {
                    int n = ring.Length / 2;
                    for (int i = 0, j = n - 1; i < n; j = i++)
                    {
                        double ai = ring[2 * i] * Q, aj = ring[2 * j] * Q;
                        if ((ai > lat) != (aj > lat)
                            && lon < (ring[2 * j + 1] * Q - ring[2 * i + 1] * Q) * (lat - ai) / (aj - ai) + ring[2 * i + 1] * Q) inside = !inside;
                    }
                }
                if (inside) { tag = p.Tag; piece = p.Index; return true; }
            }
            return false;
        }

        public bool Contains(string layer, double lat, double lon) => Contains(layer, lat, lon, out _);

        static void Check(byte[] b, int at, int n)
        {
            if (n < 0 || at + n > b.Length) throw new InvalidDataException("wildlife: truncated");
        }

        static ulong UVar(byte[] b, ref int at)
        {
            ulong v = 0;
            for (int shift = 0; shift < 64; shift += 7)
            {
                if (at >= b.Length) throw new InvalidDataException("wildlife: truncated");
                byte x = b[at++];
                v |= (ulong)(x & 0x7F) << shift;
                if ((x & 0x80) == 0) return v;
            }
            throw new InvalidDataException("wildlife: bad varint");
        }

        static long ZVar(byte[] b, ref int at)
        {
            ulong u = UVar(b, ref at);
            return (long)(u >> 1) ^ -(long)(u & 1);
        }
    }
}
