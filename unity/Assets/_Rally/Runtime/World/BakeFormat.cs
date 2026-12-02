using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Rally.World
{
    /// <summary>
    /// One chunk of a baked tile record: a four-character id (<see cref="Id"/>: "HGT0", "MASK", …) and its raw payload, as a
    /// codec produced it. The record deflates each chunk on its own, so a load can inflate and apply one chunk per step.
    /// </summary>
    public readonly struct BakeChunk
    {
        public readonly uint FourCC;
        public readonly byte[] Data;
        public BakeChunk(uint fourCC, byte[] data) { FourCC = fourCC; Data = data; }

        /// <summary>"HGT0" → its four ASCII bytes in order, read as a little-endian u32 (how the record stores it).</summary>
        public static uint Id(string s)
        {
            if (s == null || s.Length != 4) throw new ArgumentException("a chunk id has four characters", nameof(s));
            return (uint)(byte)s[0] | (uint)(byte)s[1] << 8 | (uint)(byte)s[2] << 16 | (uint)(byte)s[3] << 24;
        }

        public static string Name(uint id) => new string(new[] { (char)(id & 0xFF), (char)(id >> 8 & 0xFF), (char)(id >> 16 & 0xFF), (char)(id >> 24) });
    }

    /// <summary>The fixed fields before a record's table of contents (plan_20261130_baked_tracks §2).</summary>
    public struct BakeHeader
    {
        /// <summary>Read from a record; <see cref="BakeFormat.Write"/> always writes <see cref="BakeFormat.Version"/>.</summary>
        public ushort Format;
        /// <summary>The producers' version (TrackBake.Generator in Gameplay): a record of another generator is never applied.</summary>
        public uint Generator;
        /// <summary>The tile kind (<see cref="TileKind"/> as a byte); other record kinds may follow.</summary>
        public byte Kind;
        public int I, J;
        public double CreatedMs;
    }

    /// <summary>
    /// The byte layout of one baked tile ("GTNB" record), little-endian:
    /// <c>"GTNB" | format u16 | generator u32 | kind u8 | pad u8 | i i32 | j i32 | createdMs f64 | chunkCount u16 |
    /// TOC {fourcc u32, codec u8, rawLen u32, storedLen u32}×n | crc32 u32 | body</c>.
    /// Each chunk is stored raw or deflated (managed <see cref="DeflateStream"/>, the one the WebGL build already uses for
    /// GeoTIFF strips), whichever is smaller. The CRC covers every byte of the record except its own four, so a torn or
    /// corrupt record is refused by <see cref="BakeRecord.Parse"/> before anything is inflated or applied.
    /// </summary>
    public static class BakeFormat
    {
        /// <summary>The byte layout above. Bump on any change to it; a record of another format is refused.</summary>
        public const ushort Version = 1;
        public static readonly uint Magic = BakeChunk.Id("GTNB");
        public const byte CodecRaw = 0, CodecDeflate = 1;
        /// <summary>Bytes before the TOC: magic 4, format 2, generator 4, kind 1, pad 1, i 4, j 4, createdMs 8, chunkCount 2.</summary>
        public const int FixedHeader = 30;
        public const int TocEntry = 13;

        /// <summary>The record of <paramref name="chunks"/> (raw payloads); Fastest while baking (plan §2).</summary>
        public static byte[] Write(in BakeHeader header, IReadOnlyList<BakeChunk> chunks, CompressionLevel level = CompressionLevel.Fastest)
        {
            if (chunks.Count > ushort.MaxValue) throw new ArgumentException("too many chunks", nameof(chunks));
            var stored = new byte[chunks.Count][];
            var codec = new byte[chunks.Count];
            for (int k = 0; k < chunks.Count; k++)
            {
                var raw = chunks[k].Data ?? Array.Empty<byte>();
                var z = Deflate(raw, level);
                if (z.Length < raw.Length) { stored[k] = z; codec[k] = CodecDeflate; }
                else { stored[k] = raw; codec[k] = CodecRaw; }
            }
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true))
            {
                w.Write(Magic); w.Write(Version); w.Write(header.Generator);
                w.Write(header.Kind); w.Write((byte)0); w.Write(header.I); w.Write(header.J); w.Write(header.CreatedMs);
                w.Write((ushort)chunks.Count);
                for (int k = 0; k < chunks.Count; k++)
                {
                    w.Write(chunks[k].FourCC); w.Write(codec[k]); w.Write((uint)(chunks[k].Data?.Length ?? 0)); w.Write((uint)stored[k].Length);
                }
                w.Write(0u);   // the CRC, filled in below
                foreach (var s in stored) w.Write(s);
            }
            var bytes = ms.ToArray();
            int crcAt = CrcOffset(chunks.Count);
            uint crc = Crc(bytes, crcAt);
            bytes[crcAt] = (byte)crc; bytes[crcAt + 1] = (byte)(crc >> 8); bytes[crcAt + 2] = (byte)(crc >> 16); bytes[crcAt + 3] = (byte)(crc >> 24);
            return bytes;
        }

        internal static int CrcOffset(int chunkCount) => FixedHeader + chunkCount * TocEntry;

        /// <summary>CRC-32 of the record without the four bytes at <paramref name="crcAt"/>.</summary>
        internal static uint Crc(byte[] bytes, int crcAt)
        {
            uint c = Crc32.Update(0xFFFFFFFFu, bytes, 0, crcAt);
            c = Crc32.Update(c, bytes, crcAt + 4, bytes.Length - crcAt - 4);
            return ~c;
        }

        static byte[] Deflate(byte[] raw, CompressionLevel level)
        {
            using var ms = new MemoryStream();
            using (var z = new DeflateStream(ms, level, true)) z.Write(raw, 0, raw.Length);
            return ms.ToArray();
        }

        internal static byte[] Inflate(byte[] src, int offset, int length, int rawLength)
        {
            var raw = new byte[rawLength];
            using var ms = new MemoryStream(src, offset, length, false);
            using var z = new DeflateStream(ms, CompressionMode.Decompress);
            int got = 0;
            while (got < rawLength) { int n = z.Read(raw, got, rawLength - got); if (n <= 0) break; got += n; }
            if (got != rawLength) throw new InvalidDataException($"chunk inflated to {got} of {rawLength} bytes");
            return raw;
        }
    }

    /// <summary>
    /// A parsed record: header and table of contents checked (magic, format, bounds, CRC), chunks still stored; <see cref="Chunk"/>
    /// inflates one on demand, so a load can spread the work over steps. The generator is the caller's check (it knows the current one).
    /// </summary>
    public sealed class BakeRecord
    {
        public BakeHeader Header;
        readonly byte[] bytes;
        readonly uint[] ids;
        readonly byte[] codecs;
        readonly int[] offsets, rawLengths, storedLengths;

        BakeRecord(byte[] bytes, int count)
        {
            this.bytes = bytes;
            ids = new uint[count]; codecs = new byte[count]; offsets = new int[count]; rawLengths = new int[count]; storedLengths = new int[count];
        }

        public int Count => ids.Length;
        public uint IdAt(int k) => ids[k];
        public bool Has(uint fourCC) => Array.IndexOf(ids, fourCC) >= 0;

        /// <summary>The raw payload of the first chunk with this id, or null when the record has none.</summary>
        public byte[] Chunk(uint fourCC)
        {
            int k = Array.IndexOf(ids, fourCC);
            if (k < 0) return null;
            if (codecs[k] == BakeFormat.CodecRaw) { var r = new byte[rawLengths[k]]; Buffer.BlockCopy(bytes, offsets[k], r, 0, r.Length); return r; }
            return BakeFormat.Inflate(bytes, offsets[k], storedLengths[k], rawLengths[k]);
        }

        /// <summary>The record, or null with <paramref name="error"/> saying why (a torn write, another format, a flipped bit).</summary>
        public static BakeRecord Parse(byte[] data, out string error)
        {
            error = null;
            if (data == null || data.Length < BakeFormat.FixedHeader + 4) { error = "too short"; return null; }
            if (BitConverter.ToUInt32(data, 0) != BakeFormat.Magic) { error = "not a GTNB record"; return null; }
            var h = new BakeHeader
            {
                Format = BitConverter.ToUInt16(data, 4), Generator = BitConverter.ToUInt32(data, 6), Kind = data[10],
                I = BitConverter.ToInt32(data, 12), J = BitConverter.ToInt32(data, 16), CreatedMs = BitConverter.ToDouble(data, 20),
            };
            if (h.Format != BakeFormat.Version) { error = $"format {h.Format}, this game reads {BakeFormat.Version}"; return null; }
            int count = BitConverter.ToUInt16(data, 28);
            int crcAt = BakeFormat.CrcOffset(count);
            if (data.Length < crcAt + 4) { error = "table of contents cut off"; return null; }
            if (BitConverter.ToUInt32(data, crcAt) != BakeFormat.Crc(data, crcAt)) { error = "CRC mismatch"; return null; }
            var rec = new BakeRecord(data, count) { Header = h };
            long at = crcAt + 4;
            for (int k = 0; k < count; k++)
            {
                int e = BakeFormat.FixedHeader + k * BakeFormat.TocEntry;
                rec.ids[k] = BitConverter.ToUInt32(data, e);
                rec.codecs[k] = data[e + 4];
                uint raw = BitConverter.ToUInt32(data, e + 5), stored = BitConverter.ToUInt32(data, e + 9);
                if (rec.codecs[k] > BakeFormat.CodecDeflate || raw > int.MaxValue || at + stored > data.Length || (rec.codecs[k] == BakeFormat.CodecRaw && raw != stored))
                { error = $"chunk {BakeChunk.Name(rec.ids[k])} out of bounds"; return null; }
                rec.offsets[k] = (int)at; rec.rawLengths[k] = (int)raw; rec.storedLengths[k] = (int)stored;
                at += stored;
            }
            if (at != data.Length) { error = "trailing bytes"; return null; }
            return rec;
        }
    }

    /// <summary>CRC-32 (IEEE 802.3, reflected 0xEDB88320), the zlib / PNG one, so a record can be checked with any tool.</summary>
    public static class Crc32
    {
        static readonly uint[] Table = MakeTable();

        static uint[] MakeTable()
        {
            var t = new uint[256];
            for (uint n = 0; n < 256; n++)
            {
                uint c = n;
                for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                t[n] = c;
            }
            return t;
        }

        /// <summary>Running CRC register (start with 0xFFFFFFFF, finish with ~).</summary>
        public static uint Update(uint crc, byte[] data, int offset, int count)
        {
            for (int i = offset; i < offset + count; i++) crc = Table[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            return crc;
        }

        public static uint Of(byte[] data) => ~Update(0xFFFFFFFFu, data, 0, data.Length);
    }
}
