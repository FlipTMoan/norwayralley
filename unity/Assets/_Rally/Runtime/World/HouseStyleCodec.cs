using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Rally.World
{
    /// <summary>
    /// A tile's house styles as a small cache entry (plan_20261202_norwegian_houses §2.4). The records are in the order of the
    /// tile's OSM building answer, whose hash is part of the cache key, so no ids are stored. Layout: version, generator, then
    /// the deflated columns: count, one byte column per byte field, a measured flag, then the measured houses' eaves and ridge
    /// heights as zigzag varint deltas from the previous measured house (neighbours are alike). Columns of similar small values are what deflate packs best.
    /// </summary>
    public static class HouseStyleCodec
    {
        const byte Version = 1;

        public static byte[] Encode(IReadOnlyList<HouseStyle> styles, uint generator = HouseStyles.Generator)
        {
            var raw = EncodeRaw(styles);
            var ms = new MemoryStream();
            ms.WriteByte(Version);
            for (int k = 0; k < 4; k++) ms.WriteByte((byte)(generator >> (8 * k)));
            using (var z = new DeflateStream(ms, CompressionLevel.Optimal, true)) z.Write(raw, 0, raw.Length);
            return ms.ToArray();
        }

        /// <summary>The columns before deflate (the golden test pins these: deflate's output may differ between runtimes).</summary>
        public static byte[] EncodeRaw(IReadOnlyList<HouseStyle> styles)
        {
            var o = new MemoryStream();
            int n = styles.Count;
            Varint(o, (uint)n);
            for (int f = 0; f < ByteFields; f++)
                for (int i = 0; i < n; i++) o.WriteByte(Get(styles[i], f));
            // Measured heights only (0 = not measured, already a column of its own via the byte below): delta from the last
            // measured house, so a street of unmeasured houses between two measured ones costs nothing.
            for (int i = 0; i < n; i++) o.WriteByte(styles[i].EavesCm != 0 || styles[i].RidgeCm != 0 ? (byte)1 : (byte)0);
            int prevE = 0, prevR = 0;
            for (int i = 0; i < n; i++) if (styles[i].EavesCm != 0 || styles[i].RidgeCm != 0) { Varint(o, Zig(styles[i].EavesCm - prevE)); prevE = styles[i].EavesCm; }
            for (int i = 0; i < n; i++) if (styles[i].EavesCm != 0 || styles[i].RidgeCm != 0) { Varint(o, Zig(styles[i].RidgeCm - prevR)); prevR = styles[i].RidgeCm; }
            return o.ToArray();
        }

        /// <summary>The styles, or null when the entry is damaged, of another format version or from another generator (stale).</summary>
        public static HouseStyle[] Decode(byte[] data, uint generator = HouseStyles.Generator)
        {
            if (data == null || data.Length < 5 || data[0] != Version) return null;
            uint gen = (uint)(data[1] | data[2] << 8 | data[3] << 16 | data[4] << 24);
            if (gen != generator) return null;
            try
            {
                var raw = new MemoryStream();
                using (var z = new DeflateStream(new MemoryStream(data, 5, data.Length - 5), CompressionMode.Decompress)) z.CopyTo(raw);
                var b = raw.ToArray();
                int at = 0;
                int n = (int)ReadVarint(b, ref at);
                if (n < 0 || at + (long)n * (ByteFields + 1) > b.Length) return null;
                var s = new HouseStyle[n];
                for (int f = 0; f < ByteFields; f++)
                    for (int i = 0; i < n; i++) Set(ref s[i], f, b[at++]);
                var measured = new bool[n];
                for (int i = 0; i < n; i++) measured[i] = b[at++] != 0;
                int e = 0, r = 0;
                for (int i = 0; i < n; i++) if (measured[i]) { e += Unzig(ReadVarint(b, ref at)); s[i].EavesCm = (ushort)e; }
                for (int i = 0; i < n; i++) if (measured[i]) { r += Unzig(ReadVarint(b, ref at)); s[i].RidgeCm = (ushort)r; }
                return at == b.Length ? s : null;
            }
            catch (InvalidDataException) { return null; }
            catch (System.IndexOutOfRangeException) { return null; }
        }

        const int ByteFields = 17;
        static byte Get(in HouseStyle s, int f) => f switch
        {
            0 => (byte)s.Kind, 1 => (byte)s.Era, 2 => (byte)s.Region, 3 => s.Wall, 4 => s.Trim, 5 => s.Roof, 6 => s.Frame,
            7 => (byte)s.Jitter, 8 => (byte)s.Cladding, 9 => (byte)s.Shape, 10 => (byte)s.Window, 11 => s.PitchDeg,
            12 => s.Storeys2, 13 => s.WindowsPerStorey, 14 => s.BoardCm, 15 => s.Flags, _ => s.RidgeDir,
        };
        static void Set(ref HouseStyle s, int f, byte v)
        {
            switch (f)
            {
                case 0: s.Kind = (HouseKind)v; break; case 1: s.Era = (HouseEra)v; break; case 2: s.Region = (HouseRegion)v; break;
                case 3: s.Wall = v; break; case 4: s.Trim = v; break; case 5: s.Roof = v; break; case 6: s.Frame = v; break;
                case 7: s.Jitter = (sbyte)v; break; case 8: s.Cladding = (Cladding)v; break; case 9: s.Shape = (RoofShape)v; break;
                case 10: s.Window = (WindowStyle)v; break; case 11: s.PitchDeg = v; break; case 12: s.Storeys2 = v; break;
                case 13: s.WindowsPerStorey = v; break; case 14: s.BoardCm = v; break; case 15: s.Flags = v; break; default: s.RidgeDir = v; break;
            }
        }

        static uint Zig(int v) => (uint)((v << 1) ^ (v >> 31));
        static int Unzig(uint v) => (int)(v >> 1) ^ -(int)(v & 1);
        static void Varint(Stream o, uint v) { while (v >= 0x80) { o.WriteByte((byte)(v | 0x80)); v >>= 7; } o.WriteByte((byte)v); }
        static uint ReadVarint(byte[] b, ref int at)
        {
            uint v = 0; int shift = 0;
            while (true) { byte x = b[at++]; v |= (uint)(x & 0x7F) << shift; if (x < 0x80) return v; shift += 7; if (shift > 28) throw new System.IndexOutOfRangeException(); }
        }
    }
}
