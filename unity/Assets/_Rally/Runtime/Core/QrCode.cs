using System;
using System.Text;

namespace Rally.Core
{
    /// <summary>
    /// A minimal QR Code encoder (ISO/IEC 18004 Model 2), byte mode only, versions 1–10, written for the TEAM popup's join code
    /// (owner 2026-12-18: "add a QR code for easy joining"). It runs in the game: the room link never goes to a web service.
    /// Byte mode, the smallest version that holds the data at the chosen error correction, the standard data masks scored by the
    /// four penalty rules (lowest wins, the first on a tie). QrCodeTests check it module for module against segno (BSD) and read
    /// every symbol back. Written from the standard for this game (no third-party code).
    /// </summary>
    public sealed class QrCode
    {
        /// <summary>Error correction: L recovers ~7 % of the symbol, M ~15 %, Q ~25 %, H ~30 %.</summary>
        public enum Ecc { L, M, Q, H }

        public const int MaxVersion = 10;
        public readonly int Version, Size, Mask;
        public readonly Ecc Level;
        readonly bool[] dark, function;

        /// <summary>Dark module at column <paramref name="x"/>, row <paramref name="y"/> (0,0 top left); outside the symbol is light.</summary>
        public bool this[int x, int y] => x >= 0 && y >= 0 && x < Size && y < Size && dark[y * Size + x];

        // Per level (L, M, Q, H), index = version (0 unused): error correction codewords per block, number of blocks.
        static readonly int[,] EccPerBlock =
        {
            { 0, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18 },
            { 0, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 },
            { 0, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24 },
            { 0, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28 },
        };
        static readonly int[,] Blocks =
        {
            { 0, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4 },
            { 0, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5 },
            { 0, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8 },
            { 0, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8 },
        };

        /// <summary><paramref name="text"/> as UTF-8 bytes.</summary>
        public static QrCode EncodeText(string text, Ecc ecc = Ecc.M, int mask = -1) => EncodeBytes(Encoding.UTF8.GetBytes(text ?? ""), ecc, mask);

        /// <summary>
        /// <paramref name="data"/> in byte mode at <paramref name="ecc"/>, in the smallest version that holds it; <paramref name="mask"/>
        /// 0–7 forces a mask (tests), −1 picks the best. Throws <see cref="ArgumentException"/> when it needs more than version 10.
        /// </summary>
        public static QrCode EncodeBytes(byte[] data, Ecc ecc = Ecc.M, int mask = -1)
        {
            if (data == null) throw new ArgumentNullException(nameof(data));
            if (mask < -1 || mask > 7) throw new ArgumentOutOfRangeException(nameof(mask));
            for (int v = 1; v <= MaxVersion; v++)
            {
                int countBits = v <= 9 ? 8 : 16;
                if (4 + countBits + 8 * data.Length <= DataCodewords(v, ecc) * 8) return new QrCode(v, ecc, data, countBits, mask);
            }
            throw new ArgumentException($"{data.Length} bytes do not fit a version {MaxVersion} QR code at level {ecc}");
        }

        /// <summary>Modules left for data and error correction once the function patterns are drawn (in bits).</summary>
        static int RawModules(int v)
        {
            int n = (16 * v + 128) * v + 64;
            if (v >= 2)
            {
                int align = v / 7 + 2;
                n -= (25 * align - 10) * align - 55;
                if (v >= 7) n -= 36;
            }
            return n;
        }

        public static int DataCodewords(int v, Ecc ecc) => RawModules(v) / 8 - EccPerBlock[(int)ecc, v] * Blocks[(int)ecc, v];

        QrCode(int version, Ecc ecc, byte[] data, int countBits, int forcedMask)
        {
            Version = version; Level = ecc; Size = version * 4 + 17;
            dark = new bool[Size * Size]; function = new bool[Size * Size];
            DrawFunctionPatterns();
            DrawCodewords(Interleave(DataBits(data, countBits)));
            int best = forcedMask;
            if (best < 0)
            {
                int bestScore = int.MaxValue;
                for (int m = 0; m < 8; m++)
                {
                    ApplyMask(m); DrawFormat(m);
                    int score = Penalty();
                    if (score < bestScore) { bestScore = score; best = m; }
                    ApplyMask(m);   // XOR again: undone
                }
            }
            Mask = best;
            ApplyMask(best); DrawFormat(best);
        }

        // ---- data ------------------------------------------------------------------------------------------------------------

        byte[] DataBits(byte[] data, int countBits)
        {
            int capacity = DataCodewords(Version, Level);
            var bytes = new byte[capacity];
            int bit = 0;
            void Put(int value, int n) { for (int i = n - 1; i >= 0; i--, bit++) if (((value >> i) & 1) != 0) bytes[bit >> 3] |= (byte)(0x80 >> (bit & 7)); }
            Put(0b0100, 4);
            Put(data.Length, countBits);
            foreach (var b in data) Put(b, 8);
            bit = Math.Min(bit + 4, capacity * 8);   // terminator: up to four zero bits
            bit = (bit + 7) & ~7;                    // to a byte boundary
            for (int i = bit >> 3, pad = 0; i < capacity; i++, pad ^= 1) bytes[i] = (byte)(pad == 0 ? 0xEC : 0x11);
            return bytes;
        }

        /// <summary>The data split into blocks, each with its Reed–Solomon codewords, interleaved as the standard reads them.</summary>
        byte[] Interleave(byte[] data)
        {
            int blocks = Blocks[(int)Level, Version], eccLen = EccPerBlock[(int)Level, Version];
            int raw = RawModules(Version) / 8;
            int shortBlocks = blocks - raw % blocks, shortLen = raw / blocks;   // block lengths with their ecc; long blocks have one more
            var gen = Generator(eccLen);
            var dataBlocks = new byte[blocks][]; var eccBlocks = new byte[blocks][];
            for (int i = 0, k = 0; i < blocks; i++)
            {
                int len = shortLen - eccLen + (i < shortBlocks ? 0 : 1);
                dataBlocks[i] = new byte[len];
                Array.Copy(data, k, dataBlocks[i], 0, len); k += len;
                eccBlocks[i] = Remainder(dataBlocks[i], gen);
            }
            var result = new byte[raw];
            int n = 0;
            for (int j = 0; j <= shortLen - eccLen; j++)
                for (int i = 0; i < blocks; i++)
                    if (j < dataBlocks[i].Length) result[n++] = dataBlocks[i][j];
            for (int j = 0; j < eccLen; j++)
                for (int i = 0; i < blocks; i++) result[n++] = eccBlocks[i][j];
            return result;
        }

        static int GfMul(int a, int b)
        {
            int r = 0;
            for (int i = 7; i >= 0; i--) { r = (r << 1) ^ ((r >> 7) * 0x11D); if (((b >> i) & 1) != 0) r ^= a; }
            return r;
        }

        /// <summary>The generator polynomial (x − α⁰)…(x − α^(n−1)), coefficients from the highest degree down, the leading 1 left out.</summary>
        static byte[] Generator(int degree)
        {
            var g = new byte[degree];
            g[degree - 1] = 1;
            int root = 1;
            for (int i = 0; i < degree; i++)
            {
                for (int j = 0; j < degree; j++)
                {
                    g[j] = (byte)GfMul(g[j], root);
                    if (j + 1 < degree) g[j] ^= g[j + 1];
                }
                root = GfMul(root, 2);
            }
            return g;
        }

        static byte[] Remainder(byte[] data, byte[] gen)
        {
            var r = new byte[gen.Length];
            foreach (var b in data)
            {
                int factor = b ^ r[0];
                Array.Copy(r, 1, r, 0, r.Length - 1);
                r[r.Length - 1] = 0;
                for (int i = 0; i < r.Length; i++) r[i] ^= (byte)GfMul(gen[i], factor);
            }
            return r;
        }

        // ---- the symbol ------------------------------------------------------------------------------------------------------

        void Set(int x, int y, bool isDark) { dark[y * Size + x] = isDark; function[y * Size + x] = true; }

        void DrawFunctionPatterns()
        {
            for (int i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }   // timing
            Finder(3, 3); Finder(Size - 4, 3); Finder(3, Size - 4);
            var pos = AlignmentPositions();
            int last = pos.Length - 1;
            for (int i = 0; i <= last; i++)
                for (int j = 0; j <= last; j++)
                    if (!(i == 0 && j == 0 || i == 0 && j == last || i == last && j == 0))
                        for (int dy = -2; dy <= 2; dy++)
                            for (int dx = -2; dx <= 2; dx++) Set(pos[i] + dx, pos[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            DrawFormat(0);   // reserves the format areas (the real bits come with the mask)
            if (Version >= 7)
            {
                int rem = Version;
                for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
                int bits = Version << 12 | rem;
                for (int i = 0; i < 18; i++)
                {
                    bool b = ((bits >> i) & 1) != 0;
                    int a = Size - 11 + i % 3, c = i / 3;
                    Set(a, c, b); Set(c, a, b);
                }
            }
        }

        /// <summary>A finder pattern centred at (cx, cy) with its light separator (clipped at the edges).</summary>
        void Finder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    if (x < 0 || y < 0 || x >= Size || y >= Size) continue;
                    int d = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    Set(x, y, d != 2 && d != 4);
                }
        }

        int[] AlignmentPositions()
        {
            if (Version == 1) return Array.Empty<int>();
            int n = Version / 7 + 2;
            int step = (Version * 4 + n * 2 + 1) / (n * 2 - 2) * 2;
            var r = new int[n];
            r[0] = 6;
            for (int i = n - 1, p = Size - 7; i >= 1; i--, p -= step) r[i] = p;
            return r;
        }

        /// <summary>The 15 format bits (level, mask, BCH, XOR 0x5412), both copies, and the dark module.</summary>
        void DrawFormat(int mask)
        {
            int levelBits = Level switch { Ecc.L => 1, Ecc.M => 0, Ecc.Q => 3, _ => 2 };
            int data = levelBits << 3 | mask, rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;
            bool B(int i) => ((bits >> i) & 1) != 0;
            for (int i = 0; i <= 5; i++) Set(8, i, B(i));
            Set(8, 7, B(6)); Set(8, 8, B(7)); Set(7, 8, B(8));
            for (int i = 9; i < 15; i++) Set(14 - i, 8, B(i));
            for (int i = 0; i < 8; i++) Set(Size - 1 - i, 8, B(i));
            for (int i = 8; i < 15; i++) Set(8, Size - 15 + i, B(i));
            Set(8, Size - 8, true);
        }

        /// <summary>The codewords in the zigzag from the bottom right, two columns at a time, skipping the timing column.</summary>
        void DrawCodewords(byte[] words)
        {
            int i = 0, total = words.Length * 8;
            for (int right = Size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < Size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? Size - 1 - vert : vert;
                        if (function[y * Size + x]) continue;
                        if (i < total) dark[y * Size + x] = ((words[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                        i++;   // remainder bits stay light
                    }
            }
        }

        void ApplyMask(int m)
        {
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    if (function[y * Size + x]) continue;
                    bool flip = m switch
                    {
                        0 => (x + y) % 2 == 0,
                        1 => y % 2 == 0,
                        2 => x % 3 == 0,
                        3 => (x + y) % 3 == 0,
                        4 => (x / 3 + y / 2) % 2 == 0,
                        5 => x * y % 2 + x * y % 3 == 0,
                        6 => (x * y % 2 + x * y % 3) % 2 == 0,
                        _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                    };
                    if (flip) dark[y * Size + x] ^= true;
                }
        }

        /// <summary>
        /// The four penalty rules of ISO/IEC 18004 7.8.3 (N1 = 3, N2 = 3, N3 = 40, N4 = 10) over the whole symbol, format bits included.
        /// Encoders differ in such details (segno scores before the format bits), so they may pick another mask; any mask reads.
        /// </summary>
        int Penalty()
        {
            int score = 0, darkCount = 0;
            var line = new bool[Size];
            for (int pass = 0; pass < 2; pass++)
                for (int a = 0; a < Size; a++)
                {
                    for (int b = 0; b < Size; b++) line[b] = pass == 0 ? this[b, a] : this[a, b];
                    int run = 1;
                    for (int b = 1; b <= Size; b++)
                    {
                        if (b < Size && line[b] == line[b - 1]) { run++; continue; }
                        if (run >= 5) score += run - 2;
                        run = 1;
                    }
                    score += FinderLike(line);
                }
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    bool c = this[x, y];
                    if (c) darkCount++;
                    if (x > 0 && y > 0 && c == this[x - 1, y] && c == this[x, y - 1] && c == this[x - 1, y - 1]) score += 3;
                }
            double percent = darkCount * 100.0 / (Size * Size);
            return score + 10 * (int)(Math.Abs(percent - 50) / 5);
        }

        static readonly bool[] FinderRun = { true, false, true, true, true, false, true };

        /// <summary>1:1:3:1:1 runs with four light modules (or the edge) on one side: 40 each.</summary>
        int FinderLike(bool[] line)
        {
            int score = 0, n = line.Length;
            for (int i = 0; i + 7 <= n;)
            {
                bool match = true;
                for (int k = 0; k < 7 && match; k++) match = line[i + k] == FinderRun[k];
                if (!match) { i++; continue; }
                bool lightBefore = true, lightAfter = true;
                for (int k = Math.Max(i - 4, 0); k < i; k++) lightBefore &= !line[k];
                for (int k = i + 7; k < Math.Min(i + 11, n); k++) lightAfter &= !line[k];
                if (lightBefore || lightAfter) { score += 40; i += 7; } else i += 4;
            }
            return score;
        }
    }
}
